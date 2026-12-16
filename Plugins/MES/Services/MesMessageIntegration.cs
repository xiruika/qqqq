using System.Globalization;
using System.Threading.Channels;
using Contracts;
using Contracts.Messages;
using Contracts.Messaging;
using Plugins.MES.Configuration;
using Plugins.MES.Models;
using Plugins.MES.Models.Api;

namespace Plugins.MES.Services;

/// <summary>
/// 将设备/业务消息转换为 MES 请求。订阅回调只做入队或轻量缓存，HTTP 请求由单个后台任务按序执行。
/// </summary>
internal sealed class MesMessageIntegration : IAsyncDisposable
{
    private const int QueueCapacity = 256;
    private const int DuplicateCacheSize = 1024;

    private readonly IPluginBus _bus;
    private readonly MesApiService _api;
    private readonly Func<MesConfiguration> _configuration;
    private readonly MesProcessDataStore _processData;
    private readonly IPluginLogger _logger;
    private readonly List<IPluginSubscription> _subscriptions = [];
    private readonly Channel<WorkItem> _queue = Channel.CreateBounded<WorkItem>(
        new BoundedChannelOptions(QueueCapacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false
        });
    private readonly object _duplicateGate = new();
    private readonly HashSet<Guid> _seen = [];
    private readonly Queue<Guid> _seenOrder = new();
    private readonly Dictionary<Guid, int> _lastStates = [];
    private readonly Dictionary<(Guid UnitId, string AlarmCode), int> _lastAlarms = [];
    private CancellationTokenSource? _stop;
    private Task? _worker;
    private int _state;

    public MesMessageIntegration(
        IPluginBus bus,
        MesApiService api,
        Func<MesConfiguration> configuration,
        MesProcessDataStore processData,
        IPluginLogger logger)
    {
        _bus = bus;
        _api = api;
        _configuration = configuration;
        _processData = processData;
        _logger = logger;
    }

    public void Start()
    {
        if (Interlocked.CompareExchange(ref _state, 1, 0) != 0)
            return;

        _stop = new CancellationTokenSource();
        try
        {
            AddSubscription<EquipmentStateMessage>(OnEquipmentStateAsync, "mes-equipment-state");
            AddSubscription<AlarmStateMessage>(OnAlarmStateAsync, "mes-alarm-state");
            AddSubscription<FileUploadSucceededMessage>(OnFileUploadSucceededAsync, "mes-file-upload");
            AddSubscription<ProcessDataSnapshotMessage>(OnProcessDataSnapshotAsync, "mes-process-data");
            _worker = Task.Run(() => ConsumeAsync(_stop.Token));
        }
        catch
        {
            Interlocked.Exchange(ref _state, 2);
            CancelAndDisposeSubscriptions();
            _queue.Writer.TryComplete();
            _stop.Dispose();
            _stop = null;
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _state, 2) != 1)
            return;

        var stop = _stop;
        stop?.Cancel();

        foreach (var subscription in _subscriptions)
        {
            try { await subscription.DisposeAsync().ConfigureAwait(false); }
            catch (Exception exception) { _logger.Error("释放 MES 消息订阅失败。", exception); }
        }
        _subscriptions.Clear();
        _queue.Writer.TryComplete();

        if (_worker is not null)
        {
            try { await _worker.ConfigureAwait(false); }
            catch (Exception exception) { _logger.Error("等待 MES 消息处理任务停止失败。", exception); }
        }

        _worker = null;
        _stop = null;
        stop?.Dispose();
    }

    private void AddSubscription<TMessage>(
        Func<TMessage, MessageContext, CancellationToken, ValueTask> handler,
        string name)
        where TMessage : class, IPluginMessage
    {
        _subscriptions.Add(_bus.Subscribe(
            handler,
            new BusSubscriptionOptions
            {
                Name = name,
                Capacity = QueueCapacity,
                Overflow = BusOverflowPolicy.DropOldest
            }));
    }

    private void CancelAndDisposeSubscriptions()
    {
        foreach (var subscription in _subscriptions)
        {
            try { subscription.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
            catch (Exception) { }
        }
        _subscriptions.Clear();
    }

    private ValueTask OnEquipmentStateAsync(
        EquipmentStateMessage message,
        MessageContext context,
        CancellationToken cancellationToken) =>
        Enqueue(new EquipmentStateWorkItem(message), message.MessageId, cancellationToken);

    private ValueTask OnAlarmStateAsync(
        AlarmStateMessage message,
        MessageContext context,
        CancellationToken cancellationToken) =>
        Enqueue(new AlarmStateWorkItem(message), message.MessageId, cancellationToken);

    private ValueTask OnFileUploadSucceededAsync(
        FileUploadSucceededMessage message,
        MessageContext context,
        CancellationToken cancellationToken) =>
        Enqueue(new FileUploadWorkItem(message), message.MessageId, cancellationToken);

    private ValueTask OnProcessDataSnapshotAsync(
        ProcessDataSnapshotMessage message,
        MessageContext context,
        CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _state) != 1 || cancellationToken.IsCancellationRequested)
            return ValueTask.CompletedTask;

        _processData.Update(message);
        return ValueTask.CompletedTask;
    }

    private ValueTask Enqueue(WorkItem workItem, Guid messageId, CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _state) != 1 || cancellationToken.IsCancellationRequested)
            return ValueTask.CompletedTask;

        var duplicate = false;
        var dropped = false;
        lock (_duplicateGate)
        {
            if (_seen.Contains(messageId))
            {
                duplicate = true;
            }
            else if (!_queue.Writer.TryWrite(workItem))
            {
                dropped = true;
            }
            else
            {
                _seen.Add(messageId);
                _seenOrder.Enqueue(messageId);
                while (_seenOrder.Count > DuplicateCacheSize)
                    _seen.Remove(_seenOrder.Dequeue());
            }
        }

        if (duplicate)
            _logger.Debug($"忽略重复的 MES 消息：MessageId={messageId}。");
        else if (dropped)
            _logger.Warn($"MES 消息队列已满，丢弃消息：MessageId={messageId}。");

        return ValueTask.CompletedTask;
    }

    private async Task ConsumeAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (await _queue.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                while (_queue.Reader.TryRead(out var item))
                {
                    if (cancellationToken.IsCancellationRequested)
                        return;

                    try
                    {
                        switch (item)
                        {
                            case EquipmentStateWorkItem state:
                                await ProcessEquipmentStateAsync(state.Message, cancellationToken).ConfigureAwait(false);
                                break;
                            case AlarmStateWorkItem alarm:
                                await ProcessAlarmStateAsync(alarm.Message, cancellationToken).ConfigureAwait(false);
                                break;
                            case FileUploadWorkItem file:
                                await ProcessFileUploadAsync(file.Message, cancellationToken).ConfigureAwait(false);
                                break;
                        }
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }
                    catch (Exception exception)
                    {
                        _logger.Error("处理 MES 事件消息失败。", exception);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _logger.Error("MES 消息处理任务异常退出。", exception);
        }
    }

    private async Task ProcessEquipmentStateAsync(
        EquipmentStateMessage message,
        CancellationToken cancellationToken)
    {
        if (!TryGetConfiguration(out var configuration))
            return;

        if (_lastStates.TryGetValue(message.UnitId, out var lastState) && lastState == message.State)
        {
            _logger.Debug($"设备状态未变化，跳过 StateAndStopReasonUpload：状态={message.State}。");
            return;
        }
        _lastStates[message.UnitId] = message.State;

        var request = MesRequestFactory.CreateStateUpload(
            configuration,
            message.State,
            message.StartTime ?? message.OccurredAt);
        var result = await _api.StateAndStopReasonUploadAsync(request, cancellationToken).ConfigureAwait(false);
        LogIfFailed("StateAndStopReasonUpload", result);
    }

    private async Task ProcessAlarmStateAsync(
        AlarmStateMessage message,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(message.AlarmCode) || message.AlarmValue is not (0 or 1))
        {
            _logger.Warn(
                $"忽略无效的报警消息：AlarmCode={message.AlarmCode}，AlarmValue={message.AlarmValue}。");
            return;
        }

        if (!TryGetConfiguration(out var configuration))
            return;

        var key = (message.UnitId, message.AlarmCode);
        if (_lastAlarms.TryGetValue(key, out var lastValue) && lastValue == message.AlarmValue)
        {
            _logger.Debug($"报警状态未变化，跳过 AlarmUpload：{message.AlarmCode}={message.AlarmValue}。");
            return;
        }
        _lastAlarms[key] = message.AlarmValue;

        var request = MesRequestFactory.CreateAlarmUpload(
            configuration,
            message.AlarmCode,
            message.AlarmValue,
            message.OccurredAt);
        var result = await _api.AlarmUploadAsync(request, cancellationToken).ConfigureAwait(false);
        LogIfFailed("AlarmUpload", result);
    }

    private async Task ProcessFileUploadAsync(
        FileUploadSucceededMessage message,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(message.WipCode) ||
            string.IsNullOrWhiteSpace(message.FilePath) ||
            string.IsNullOrWhiteSpace(message.FileName) ||
            message.Passed is not (0 or 1))
        {
            _logger.Warn("忽略字段无效的文件上传完成消息。");
            return;
        }

        if (!TryGetConfiguration(out var configuration))
            return;

        var request = MesRequestFactory.CreateFileUpload(
            configuration,
            message.WipCode,
            message.Passed,
            message.FilePath,
            message.FileName,
            message.CollectTime);
        var result = await _api.File_PathUploadAsync(request, cancellationToken).ConfigureAwait(false);
        LogIfFailed("File_PathUpload", result);
    }

    private bool TryGetConfiguration(out MesConfiguration configuration)
    {
        configuration = _configuration().Copy();
        if (!configuration.Enabled)
            return false;

        var missing = configuration.GetMissingFields();
        if (missing.Count > 0)
        {
            _logger.Warn("MES 消息未上传，配置不完整，缺少：" + string.Join("、", missing) + "。");
            return false;
        }

        return true;
    }

    private void LogIfFailed<TResponse>(string interfaceName, MesApiResult<TResponse> result)
    {
        if (result.IsSuccess || result.IsCanceled)
            return;

        var error = result.ErrorMessage ??
            result.Message ??
            string.Join("；", result.ValidationErrors);
        _logger.Warn(
            $"MES {interfaceName} 上传失败：状态={result.Status}，" +
            $"HTTP状态码={result.StatusCode?.ToString(CultureInfo.InvariantCulture) ?? "无"}，" +
            $"返回码={result.ReturnCode}，原因={error}。");
    }

    private abstract record WorkItem;
    private sealed record EquipmentStateWorkItem(EquipmentStateMessage Message) : WorkItem;
    private sealed record AlarmStateWorkItem(AlarmStateMessage Message) : WorkItem;
    private sealed record FileUploadWorkItem(FileUploadSucceededMessage Message) : WorkItem;
}
