using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using Contracts;
using Contracts.Messages;
using Contracts.Messaging;
using Plugins.SocketGateway.Configuration;
using Plugins.SocketGateway.Protocol;
using Plugins.SocketGateway.Server;
using Plugins.SocketGateway.Views;

namespace Plugins.SocketGateway;

public sealed class SocketGatewayPlugin : IPlugin, IPluginViewProvider
{
    private const int MaxPendingTriggers = 1024;
    private const int MaxLogEntries = 200;

    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private readonly List<IPluginSubscription> _subscriptions = [];
    private readonly object _logGate = new();
    private readonly List<SocketGatewayLogEntry> _logs = [];
    private readonly object _triggerGate = new();
    private readonly Dictionary<int, long> _pendingTriggers = [];
    private readonly Queue<int> _pendingTriggerOrder = [];
    private IPluginContext? _context;
    private IPluginBus? _bus;
    private SocketGatewayConfiguration _configuration = new();
    private SocketGatewayServer? _server;
    private SocketGatewayView? _view;
    private string? _startupNotice;
    private long _eventSequence;
    private int _triggerId;
    private int _disposed;

    private string SettingsFile => Path.Combine(_context!.DataDirectory, "socket.json");

    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _context = context;
        _bus = context.Runtime.Bus;
        Directory.CreateDirectory(context.DataDirectory);

        var configuration = LoadOrImportConfiguration(context, out var notice);
        Volatile.Write(ref _configuration, configuration);
        _startupNotice = notice;
        if (notice is not null)
            context.Logger.Warn(notice);

        SubscribeToBus();
        context.Logger.Info(
            $"外设服务器插件初始化完成，监听配置 {configuration.ListenIp}:{configuration.ListenPort}，" +
            $"最大客户端数 {configuration.MaxClients}。");
        return Task.CompletedTask;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_server is not null)
                return;

            var candidate = Volatile.Read(ref _configuration).Copy();
            try
            {
                await StartServerCoreAsync(candidate, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                RecordEvent("系统", $"外设服务器自动启动失败：{ex.GetBaseException().Message}", SocketLogLevel.Error);
            }
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopServerCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        await StopAsync(CancellationToken.None).ConfigureAwait(false);

        foreach (var subscription in _subscriptions)
        {
            try
            {
                await subscription.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _context?.Logger.Error("释放外设服务器消息总线订阅失败。", ex);
            }
        }

        _subscriptions.Clear();
        _bus = null;
        _view = null;
        _context = null;
    }

    public FrameworkElement CreateView() => _view ??= new SocketGatewayView(this);

    internal SocketGatewayConfiguration GetConfiguration() => Volatile.Read(ref _configuration).Copy();

    internal string? StartupNotice => _startupNotice;

    internal void SaveConfiguration(SocketGatewayConfiguration configuration)
    {
        var context = _context ?? throw new InvalidOperationException("外设服务器插件尚未初始化。");
        var candidate = configuration.Copy();
        candidate.Validate();
        candidate.Save(SettingsFile);
        Volatile.Write(ref _configuration, candidate);
        _startupNotice = null;
        context.Logger.Info(
            $"外设服务器配置已保存（监听 {candidate.ListenIp}:{candidate.ListenPort}，" +
            $"最大客户端数 {candidate.MaxClients}，进站校验 {(candidate.NeedsInboundCheck ? "开启" : "关闭")}）。");
    }

    internal async Task StartServerAsync(SocketGatewayConfiguration configuration)
    {
        var candidate = configuration.Copy();
        candidate.Validate();

        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_server is not null)
                return;

            SaveConfiguration(candidate);
            await StartServerCoreAsync(candidate, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    internal async Task StopServerAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopServerCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    internal async Task<int> BroadcastCommandAsync(int deviceId, int orderId)
    {
        var server = Volatile.Read(ref _server) ?? throw new InvalidOperationException("外设服务器未启动。");
        var order = new OrderInfoMessage
        {
            DeviceID = deviceId,
            OrderID = orderId,
            TriggerID = Interlocked.Increment(ref _triggerId)
        };
        var sent = await server.SendOrderAsync(order, CancellationToken.None).ConfigureAwait(false);
        RecordEvent("MES->客户端", FormatOrderLog(order), SocketLogLevel.Info);
        return sent;
    }

    internal SocketServerStatus GetServerStatus()
    {
        var server = Volatile.Read(ref _server);
        if (server is not null)
            return server.GetStatus();

        var configuration = Volatile.Read(ref _configuration);
        return new SocketServerStatus(false, configuration.ListenIp, configuration.ListenPort, configuration.MaxClients, []);
    }

    internal IReadOnlyList<SocketGatewayLogEntry> GetLogs(out long sequence)
    {
        lock (_logGate)
        {
            sequence = _eventSequence;
            return _logs.ToArray();
        }
    }

    private void SubscribeToBus()
    {
        if (_bus is null)
            return;

        _subscriptions.Add(_bus.Subscribe<DeviceOrderMessage>(OnDeviceOrderAsync));
        _context?.Logger.Info("外设服务器消息总线订阅已建立。");
    }

    private async ValueTask OnDeviceOrderAsync(
        DeviceOrderMessage message,
        MessageContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            var server = Volatile.Read(ref _server);
            if (server is null)
            {
                _context?.Logger.Debug(
                    $"外设服务器未运行，忽略 PLC 指令：设备ID={message.DeviceId} 命令ID={message.OrderId}。");
                return;
            }

            var wireTriggerId = Interlocked.Increment(ref _triggerId);
            RememberTrigger(wireTriggerId, message.TriggerId);
            var order = new OrderInfoMessage
            {
                DeviceID = message.DeviceId,
                OrderID = message.OrderId,
                TriggerID = wireTriggerId
            };
            await server.SendOrderAsync(order, cancellationToken).ConfigureAwait(false);
            RecordEvent("MES->客户端", FormatOrderLog(order), SocketLogLevel.Info);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            RecordEvent("系统", $"转发 PLC 指令失败：{ex.GetBaseException().Message}", SocketLogLevel.Error);
        }
    }

    private async Task StartServerCoreAsync(SocketGatewayConfiguration configuration, CancellationToken cancellationToken)
    {
        var server = new SocketGatewayServer(configuration, OnLegacyMessageAsync, RecordServerLog);
        try
        {
            await server.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await server.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        Volatile.Write(ref _server, server);
    }

    private async Task StopServerCoreAsync()
    {
        var server = Interlocked.Exchange(ref _server, null);
        if (server is not null)
            await server.DisposeAsync().ConfigureAwait(false);
    }

    private async ValueTask OnLegacyMessageAsync(LegacyMessage message, CancellationToken cancellationToken)
    {
        switch (message)
        {
            case EquipAlarmMessage alarm:
                if (alarm.DeviceID == -99999)
                    await HandleAlarmAsync(alarm, cancellationToken).ConfigureAwait(false);
                break;
            case OrderInfoMessage order:
                await HandleOrderFeedbackAsync(order, cancellationToken).ConfigureAwait(false);
                break;
        }
    }

    private async ValueTask HandleOrderFeedbackAsync(OrderInfoMessage order, CancellationToken cancellationToken)
    {
        if (order.DeviceID == -1)
            return;
        if (order.DeviceID == -99999)
            return;
        if (order.OrderID == -99999)
            return;

        var dataInfo = order.Result
            ? $"设备ID:{order.DeviceID}  命令ID:{order.OrderID}  触发ID:{order.TriggerID}  反馈结果:{order.Result}  反馈数据:{order.Data}"
            : $"设备ID:{order.DeviceID}  命令ID:{order.OrderID}  触发ID:{order.TriggerID}  反馈结果:{order.Result}  NG原因:{order.Reason}  反馈数据:{order.Data}";
        RecordEvent("客户端->MES", dataInfo, SocketLogLevel.Info);

        long? resolvedTriggerId = null;
        lock (_triggerGate)
        {
            if (_pendingTriggers.TryGetValue(order.TriggerID, out var plcTriggerId))
                resolvedTriggerId = plcTriggerId;
        }

        var configuration = Volatile.Read(ref _configuration);
        var needsInboundCheck = configuration.NeedsInboundCheck &&
            (configuration.NeedsInboundCheckDevices.Count == 0 ||
             configuration.NeedsInboundCheckDevices.Contains(order.DeviceID));

        var bus = _bus;
        if (bus is null)
            return;

        var feedback = new DeviceFeedbackMessage(
            order.DeviceID,
            order.OrderID,
            order.Result,
            order.Data ?? "",
            needsInboundCheck,
            resolvedTriggerId,
            order.Reason);
        await bus.PublishAsync(feedback, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask HandleAlarmAsync(EquipAlarmMessage alarm, CancellationToken cancellationToken)
    {
        var details = alarm.AlarmDetailDataList ?? [];
        var dataInfo = "报警编码：" + string.Concat(details.Select(detail => (detail.Address ?? "") + ";"));
        RecordEvent("报警采集->MES", dataInfo, SocketLogLevel.Info);

        var bus = _bus;
        if (bus is null)
            return;

        foreach (var detail in details)
        {
            var code = (detail.Address ?? "").Trim();
            if (code.Length == 0)
            {
                RecordEvent("系统", "忽略报警明细：报警编码为空。", SocketLogLevel.Warn);
                continue;
            }

            var unitId = DeterministicGuid($"{(detail.Station ?? "").Trim()}|{code}");
            var alarmValue = detail.IsRiseEdge ? 1 : 0;
            var occurredAt = detail.StartTime == default ? DateTimeOffset.Now : ToDateTimeOffset(detail.StartTime);
            var message = new AlarmStateMessage(unitId, code, alarmValue)
            {
                OccurredAt = occurredAt
            };
            await bus.PublishAsync(message, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }

    private void RememberTrigger(int wireTriggerId, long plcTriggerId)
    {
        lock (_triggerGate)
        {
            _pendingTriggers[wireTriggerId] = plcTriggerId;
            _pendingTriggerOrder.Enqueue(wireTriggerId);
            while (_pendingTriggerOrder.Count > MaxPendingTriggers)
            {
                var expired = _pendingTriggerOrder.Dequeue();
                _pendingTriggers.Remove(expired);
            }
        }
    }

    private void RecordServerLog(SocketLogLevel level, string message) =>
        RecordEvent("Socket", message, level);

    private void RecordEvent(string source, string message, SocketLogLevel level)
    {
        lock (_logGate)
        {
            _logs.Add(new SocketGatewayLogEntry(DateTimeOffset.Now, source, message, level));
            if (_logs.Count > MaxLogEntries)
                _logs.RemoveRange(0, _logs.Count - MaxLogEntries);
            _eventSequence++;
        }

        var logger = _context?.Logger;
        if (logger is null)
            return;

        switch (level)
        {
            case SocketLogLevel.Warn:
                logger.Warn($"{source}：{message}");
                break;
            case SocketLogLevel.Error:
                logger.Error($"{source}：{message}");
                break;
            default:
                logger.Info($"{source}：{message}");
                break;
        }
    }

    private SocketGatewayConfiguration LoadOrImportConfiguration(
        IPluginContext context,
        out string? notice)
    {
        var settingsFile = Path.Combine(context.DataDirectory, "socket.json");
        if (File.Exists(settingsFile))
        {
            try
            {
                notice = null;
                return SocketGatewayConfiguration.Load(settingsFile);
            }
            catch (Exception ex)
            {
                notice = $"外设服务器配置读取失败：{ex.Message}，已使用默认配置。配置文件：{settingsFile}";
                return new SocketGatewayConfiguration();
            }
        }

        var legacyPath = Path.Combine(AppContext.BaseDirectory, "SysConfig", "ServerNet.xml");
        if (SocketGatewayConfiguration.TryImportLegacyXml(legacyPath, out var imported, out _) && imported is not null)
        {
            notice = $"未找到 socket.json，已从旧配置 {legacyPath} 导入监听地址 {imported.ListenIp}:{imported.ListenPort}。";
            TrySaveQuietly(imported, settingsFile, context.Logger);
            return imported;
        }

        var defaults = new SocketGatewayConfiguration();
        notice = $"未找到外设服务器配置，已使用默认监听地址 {defaults.ListenIp}:{defaults.ListenPort}，请确认后保存。";
        TrySaveQuietly(defaults, settingsFile, context.Logger);
        return defaults;
    }

    private void TrySaveQuietly(SocketGatewayConfiguration configuration, string filename, IPluginLogger logger)
    {
        try
        {
            configuration.Save(filename);
        }
        catch (Exception ex)
        {
            logger.Warn($"写入外设服务器配置失败：{ex.Message}");
        }
    }

    private static string FormatOrderLog(OrderInfoMessage order)
    {
        var data = string.IsNullOrEmpty(order.Data) ? "null" : order.Data;
        return $"设备ID:{order.DeviceID}  命令ID:{order.OrderID}  触发ID:{order.TriggerID}  数据:{data}";
    }

    private static DateTimeOffset ToDateTimeOffset(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => new DateTimeOffset(value),
        DateTimeKind.Local => new DateTimeOffset(value),
        _ => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Local))
    };

    private static Guid DeterministicGuid(string text)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return new Guid(hash.AsSpan(0, 16));
    }
}

internal sealed record SocketGatewayLogEntry(DateTimeOffset Time, string Source, string Message, SocketLogLevel Level);
