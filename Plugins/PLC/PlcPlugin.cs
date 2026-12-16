using System.Globalization;
using System.IO;
using System.Threading.Channels;
using System.Windows;
using Contracts;
using Contracts.Messages;
using Contracts.Messaging;

namespace Plugins.PLC;

public sealed class PlcPlugin : IPlugin, IPluginViewProvider
{
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private readonly Func<string, ConnectionConfiguration, IPluginLogger, IPlcClient> _createClient;
    private readonly List<IPluginSubscription> _busSubscriptions = [];
    private readonly object _orderGate = new();
    private readonly Dictionary<Guid, long> _pendingOrderTriggers = [];
    private IPluginContext? _context;
    private IPluginBus? _bus;
    private PlcConfiguration _configuration = null!;
    private PlcPortLoop? _signal;
    private PlcPortLoop? _mes;
    private Channel<PlcEvent>? _events;
    private Task? _eventWorker;
    private PlcView? _view;
    private PlcDataFiles? _data;
    private PlcTestSession? _test;

    public PlcPlugin() : this(PlcLibraryClient.Create) { }

    internal PlcPlugin(Func<string, ConnectionConfiguration, IPluginLogger, IPlcClient> createClient) =>
        _createClient = createClient;

    /// <summary>Runs on a background task. Consumers can enqueue asynchronous business work here.</summary>
    public event Action<PlcEvent>? EventReceived;

    private string SettingsFile => Path.Combine(_context!.DataDirectory, "plc.json");
    private IPluginLogger Logger => _context!.Logger;
    internal PlcTestSession Test => _test ?? throw new InvalidOperationException("PLC 插件尚未初始化。");
    internal PlcConfiguration EditConfiguration() => Volatile.Read(ref _configuration).Copy();

    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _context = context;
        Directory.CreateDirectory(context.DataDirectory);
        _configuration = PlcConfiguration.Load(SettingsFile);
        _data = new PlcDataFiles(context.DataDirectory);
        _test = new PlcTestSession(_createClient, Logger);
        _bus = context.Runtime.Bus;
        SubscribeToBus();
        return Task.CompletedTask;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_events != null)
                return;

            var channel = Channel.CreateUnbounded<PlcEvent>(new UnboundedChannelOptions { SingleReader = true });
            var signal = NewPort(PlcPort.Signal, _configuration.Signal, channel);
            var mes = NewPort(PlcPort.Mes, _configuration.Mes, channel);
            Volatile.Write(ref _events, channel);
            _eventWorker = Task.Run(() => ProcessEventsAsync(channel));
            Test.Enable();
            Volatile.Write(ref _signal, signal);
            Volatile.Write(ref _mes, mes);
            signal.Start();
            mes.Start();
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
            if (_events == null)
                return;

            var signal = Interlocked.Exchange(ref _signal, null);
            var mes = Interlocked.Exchange(ref _mes, null);
            await Task.WhenAll(signal!.StopAsync(), mes!.StopAsync(), Test.DisableAsync()).ConfigureAwait(false);
            _events.Writer.TryComplete();
            if (_eventWorker != null)
                await _eventWorker.ConfigureAwait(false);
            lock (_orderGate)
                _pendingOrderTriggers.Clear();
            Volatile.Write(ref _events, null);
            _eventWorker = null;
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);

        foreach (var subscription in _busSubscriptions)
        {
            try
            {
                await subscription.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _context?.Logger.Error("释放 PLC 消息总线订阅失败。", ex);
            }
        }

        _busSubscriptions.Clear();
        _bus = null;
        EventReceived = null;
        _view = null;
        _context = null;
    }

    public FrameworkElement CreateView() => _view ??= new PlcView(this);

    private void SubscribeToBus()
    {
        if (_bus is null)
        {
            return;
        }

        _busSubscriptions.Add(_bus.Subscribe<DeviceFeedbackMessage>(OnDeviceFeedbackAsync));
        _busSubscriptions.Add(_bus.Subscribe<AcquisitionResultMessage>(OnAcquisitionResultAsync));
        _busSubscriptions.Add(_bus.Subscribe<ScanResultMessage>(OnScanResultAsync));
        _busSubscriptions.Add(_bus.Subscribe<ComponentInstallResultMessage>(OnComponentInstallResultAsync));
        _busSubscriptions.Add(_bus.Subscribe<MaterialResultMessage>(OnMaterialResultAsync));
        _busSubscriptions.Add(_bus.Subscribe<PermissionResultMessage>(OnPermissionResultAsync));
        _busSubscriptions.Add(_bus.Subscribe<ProcessParametersMessage>(OnProcessParametersAsync));
        _busSubscriptions.Add(_bus.Subscribe<CellExitResultMessage>(OnCellExitResultAsync));

        Logger.Info("PLC 消息总线订阅已建立。");
    }

    private ValueTask OnDeviceFeedbackAsync(
        DeviceFeedbackMessage message,
        MessageContext context,
        CancellationToken cancellationToken)
    {
        var accepted = ReceiveDeviceFeedback(
            new DeviceFeedback(
                message.DeviceId,
                message.OrderId,
                message.Success,
                message.Data,
                message.TriggerId,
                message.Reason),
            message.NeedsInboundCheck);

        if (!accepted)
        {
            _context?.Logger.Debug(
                $"PLC 未接受设备反馈：DeviceId={message.DeviceId}，" +
                $"OrderId={message.OrderId}。");
        }

        return ValueTask.CompletedTask;
    }

    private ValueTask OnAcquisitionResultAsync(
        AcquisitionResultMessage message,
        MessageContext context,
        CancellationToken cancellationToken)
    {
        if (!QueueAcquisitionResult(message.UnitId, message.Result, message.Data))
        {
            _context?.Logger.Debug(
                $"PLC 未接受采集结果：UnitId={message.UnitId}。");
        }

        return ValueTask.CompletedTask;
    }

    private ValueTask OnScanResultAsync(
        ScanResultMessage message,
        MessageContext context,
        CancellationToken cancellationToken)
    {
        if (!QueueScanResult(
                message.DeviceId,
                (PlcScanType)message.ScanType,
                message.Result,
                message.Data.ToArray()))
        {
            _context?.Logger.Debug(
                $"PLC 未接受扫码结果：DeviceId={message.DeviceId}。");
        }

        return ValueTask.CompletedTask;
    }

    private ValueTask OnComponentInstallResultAsync(
        ComponentInstallResultMessage message,
        MessageContext context,
        CancellationToken cancellationToken)
    {
        if (!QueueComponentInstallResult(
                (PlcScanType)message.ScanType,
                message.Result,
                message.Data.ToArray()))
        {
            _context?.Logger.Debug(
                $"PLC 未接受零部件结果：ScanType={message.ScanType}。");
        }

        return ValueTask.CompletedTask;
    }

    private ValueTask OnMaterialResultAsync(
        MaterialResultMessage message,
        MessageContext context,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<PlcMaterialAction>(
                message.Action,
                ignoreCase: true,
                out var action))
        {
            _context?.Logger.Warn($"PLC 收到未知物料动作：{message.Action}。");
            return ValueTask.CompletedTask;
        }

        if (!QueueMaterialResult(
                (PlcScanType)message.ScanType,
                action,
                message.Result))
        {
            _context?.Logger.Debug(
                $"PLC 未接受物料结果：ScanType={message.ScanType}。");
        }

        return ValueTask.CompletedTask;
    }

    private ValueTask OnPermissionResultAsync(
        PermissionResultMessage message,
        MessageContext context,
        CancellationToken cancellationToken)
    {
        if (QueuePermissionResult(
                message.Result,
                message.Permission,
                message.UserName) == 0)
        {
            _context?.Logger.Debug("PLC 未找到权限校验单元。");
        }

        return ValueTask.CompletedTask;
    }

    private ValueTask OnProcessParametersAsync(
        ProcessParametersMessage message,
        MessageContext context,
        CancellationToken cancellationToken)
    {
        if (!QueueProcessParameters(message.Values.ToArray()))
        {
            _context?.Logger.Debug("PLC 未接受工艺参数。");
        }

        return ValueTask.CompletedTask;
    }

    private ValueTask OnCellExitResultAsync(
        CellExitResultMessage message,
        MessageContext context,
        CancellationToken cancellationToken)
    {
        if (!QueueCellExitResult(
                message.RequestId,
                message.Online,
                message.BypassMode,
                message.ResponseCode,
                message.ReasonListIsNull,
                message.SaveOffline))
        {
            _context?.Logger.Debug(
                $"PLC 未接受电芯出站结果：RequestId={message.RequestId}。");
        }

        return ValueTask.CompletedTask;
    }

    private void PublishToBus(PlcEvent item, string? archivePath = null)
    {
        if (_bus is null)
        {
            return;
        }

        switch (item)
        {
            case DeviceOrder order:
                _bus.TryPublish(new DeviceOrderMessage(
                    order.UnitId,
                    order.DeviceId,
                    order.OrderId,
                    order.TriggerId)
                {
                    OccurredAt = order.At
                });
                break;

            case InboundBarcode inbound:
                var feedback = new DeviceFeedbackMessage(
                    inbound.Feedback.DeviceId,
                    inbound.Feedback.OrderId,
                    inbound.Feedback.Success,
                    inbound.Feedback.Data,
                    false,
                    inbound.Feedback.TriggerId,
                    inbound.Feedback.Reason)
                {
                    OccurredAt = inbound.At
                };

                _bus.TryPublish(new InboundBarcodeMessage(inbound.UnitId, feedback)
                {
                    OccurredAt = inbound.At
                });
                break;

            case ScanRequested scan:
                _bus.TryPublish(new ScanRequestedMessage(
                    scan.UnitId,
                    scan.DeviceId,
                    (int)scan.ScanType)
                {
                    OccurredAt = scan.At
                });
                break;

            case ScanMatched matched:
                _bus.TryPublish(new ScanMatchedMessage(
                    matched.UnitId,
                    matched.DeviceId,
                    (int)matched.ScanType,
                    matched.Barcode)
                {
                    OccurredAt = matched.At
                });
                break;

            case ComponentInstallRequested component:
                _bus.TryPublish(new ComponentInstallRequestedMessage(
                    component.UnitId,
                    (int)component.ScanType,
                    component.Barcode)
                {
                    OccurredAt = component.At
                });
                break;

            case PlcMaterialReport material:
                _bus.TryPublish(new MaterialReportMessage(
                    material.UnitId,
                    (int)material.ScanType,
                    material.Action.ToString(),
                    material.Barcode,
                    material.Quantity)
                {
                    OccurredAt = material.At
                });
                break;

            case PermissionRequested permission:
                _bus.TryPublish(new PermissionRequestedMessage(
                    permission.UnitId,
                    permission.Account)
                {
                    OccurredAt = permission.At
                });
                break;

            case EquipmentState state:
                _bus.TryPublish(new EquipmentStateMessage(
                    state.UnitId,
                    state.State,
                    state.StartTime)
                {
                    OccurredAt = state.At
                });
                break;

            case ProductionData production:
                _bus.TryPublish(new ProductionRecordMessage(
                    production.Values.Count > 0 ? production.Values[0] : "",
                    production.Kind.ToString(),
                    production.Values,
                    production.SaveData)
                {
                    OccurredAt = production.At
                });
                break;

            case CellExit exit:
                _bus.TryPublish(new CellExitMessage(
                    exit.UnitId,
                    exit.RequestId,
                    exit.Barcode,
                    exit.InternalCode,
                    exit.ScanTime,
                    exit.NgType,
                    exit.Materials
                        .Select(material => new MaterialConsumptionMessage(
                            material.Barcode,
                            material.Quantity,
                            material.UsedUp))
                        .ToArray(),
                    archivePath)
                {
                    OccurredAt = exit.At
                });
                break;
        }
    }

    internal async Task SaveAndApplyAsync(PlcConfiguration settings)
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            var channel = _events ?? throw new InvalidOperationException("PLC 插件尚未启动。");
            var candidate = settings.Copy();
            candidate.ValidateAndFillDefaults();
            var oldSignal = _signal!;
            var oldMes = _mes!;
            var newSignal = NeedsRestart(oldSignal, candidate.Signal) ? NewPort(PlcPort.Signal, candidate.Signal, channel) : oldSignal;
            var newMes = NeedsRestart(oldMes, candidate.Mes) ? NewPort(PlcPort.Mes, candidate.Mes, channel) : oldMes;

            candidate.Save(SettingsFile);
            var replacingSignal = newSignal != oldSignal;
            var replacingMes = newMes != oldMes;

            await Task.WhenAll(
                replacingSignal ? oldSignal.StopAsync(newSignal) : Task.CompletedTask,
                replacingMes ? oldMes.StopAsync(newMes) : Task.CompletedTask).ConfigureAwait(false);

            Volatile.Write(ref _configuration, candidate);
            if (replacingSignal)
            {
                Volatile.Write(ref _signal, newSignal);
                newSignal.Start();
            }
            if (replacingMes)
            {
                Volatile.Write(ref _mes, newMes);
                newMes.Start();
            }
            Logger.Info("PLC 配置已保存并应用。");
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public PlcPortStatus GetStatus(PlcPort port) =>
        (port == PlcPort.Signal ? Volatile.Read(ref _signal) : Volatile.Read(ref _mes))?.Status
        ?? new PlcPortStatus(PlcConnectionState.Stopped, 0);

    public bool ReceiveDeviceFeedback(DeviceFeedback feedback, bool needsInboundCheck)
    {
        var signal = Volatile.Read(ref _signal);
        if (signal == null || !signal.Configuration.PollEnabled || feedback.DeviceId == -1 || feedback.OrderId == -99999)
            return false;

        var acquisition = signal.Units.Where(unit => unit.Kind == PlcUnitKind.AcqSignal && unit.DeviceId == feedback.DeviceId).ToArray();
        if (acquisition.Length > 0)
        {
            var unit = acquisition.FirstOrDefault(unit => unit.OrderId == feedback.OrderId);
            if (unit is not { Enabled: true })
                return false;
            if (!AcceptTrigger(unit.Id, feedback.TriggerId))
                return false;
            if (feedback.Success && needsInboundCheck)
                return Volatile.Read(ref _events)?.Writer.TryWrite(new InboundBarcode(unit.Id, DateTimeOffset.UtcNow, feedback)) == true;
            return signal.Enqueue(unit, feedback.Success ? 1 : 2, [feedback.Data]);
        }

        if (!signal.Units.Any(unit => unit.Kind is PlcUnitKind.ScanSignal or PlcUnitKind.CompInstall &&
            unit.DeviceId == feedback.DeviceId))
            return false;
        return !feedback.Success || signal.AcceptBarcode(feedback.DeviceId, feedback.Data);
    }

    private bool AcceptTrigger(Guid unitId, long? triggerId)
    {
        lock (_orderGate)
        {
            if (triggerId is long value)
            {
                if (!_pendingOrderTriggers.TryGetValue(unitId, out var expected) || expected != value)
                    return false;
                _pendingOrderTriggers.Remove(unitId);
                return true;
            }

            _pendingOrderTriggers.Remove(unitId);
            return true;
        }
    }

    public bool QueueAcquisitionResult(Guid unitId, int result, string data)
    {
        var signal = Volatile.Read(ref _signal);
        return signal?.Enqueue(signal.Units.FirstOrDefault(unit => unit.Kind == PlcUnitKind.AcqSignal && unit.Id == unitId),
            result, [data]) == true;
    }

    public bool QueueScanResult(int deviceId, PlcScanType type, int result, params string[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var signal = Volatile.Read(ref _signal);
        return signal?.Enqueue(signal.FindScan(deviceId, type), result, data) == true;
    }

    public bool QueueComponentInstallResult(PlcScanType type, int result, params string[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var signal = Volatile.Read(ref _signal);
        return signal?.Enqueue(signal.Units.FirstOrDefault(unit => unit.Kind == PlcUnitKind.CompInstall && unit.ScanType == type),
            result, data) == true;
    }

    public bool QueueMaterialResult(PlcScanType type, PlcMaterialAction action, int result)
    {
        var signal = Volatile.Read(ref _signal);
        var target = action switch
        {
            PlcMaterialAction.Unload => PlcUnitKind.ScanSignal,
            PlcMaterialAction.Remove => PlcUnitKind.CompInstall,
            _ => (PlcUnitKind?)null
        };
        return target != null && signal?.Enqueue(
            signal.Units.FirstOrDefault(unit => unit.Kind == target && unit.ScanType == type), result, null) == true;
    }

    public int QueuePermissionResult(int result, string permission, string userName)
    {
        var signal = Volatile.Read(ref _signal);
        return signal?.Units.Count(unit =>
            unit.Kind == PlcUnitKind.LimitVerify && signal.Enqueue(unit, result, [permission, userName])) ?? 0;
    }

    public bool QueueProcessParameters(int anodeLayers, int cathodeLayers, decimal separatorTension,
        decimal anodeFeed, decimal anodeTension, decimal cathodeFeed, decimal cathodeTension)
    {
        var culture = CultureInfo.InvariantCulture;
        return QueueProcessParameters(anodeLayers.ToString(culture), cathodeLayers.ToString(culture),
            (separatorTension * 100).ToString("F0", culture), (anodeFeed * 100).ToString("F0", culture),
            (anodeTension * 100).ToString("F0", culture), (cathodeFeed * 100).ToString("F0", culture),
            (cathodeTension * 100).ToString("F0", culture));
    }

    public bool QueueProcessParameters(params string[] values)
    {
        var signal = Volatile.Read(ref _signal);
        return Volatile.Read(ref _configuration).EnableObtainParam && signal?.Enqueue(
            signal.Units.FirstOrDefault(unit => unit.Kind == PlcUnitKind.ObtainProcPar), 1, values) == true;
    }

    public IReadOnlyList<PendingCellExit> GetPendingCellExits() => _data?.Pending() ?? [];

    public bool QueueCellExitResult(Guid requestId, bool online, bool bypassMode, string? responseCode, bool reasonListIsNull,
        bool saveOffline = false)
    {
        var job = _data?.Find(requestId);
        if (job is not { ArchivePath: not null } || !File.Exists(job.ArchivePath))
            return false;

        var result = !online || bypassMode || (responseCode == "0" && reasonListIsNull) ? 1 : 2;
        return QueueExit(job, result, !online && saveOffline);
    }

    private bool QueueExit(PendingCellExit job, int result, bool saveOffline)
    {
        var mes = Volatile.Read(ref _mes);
        if (mes == null || !_data!.ReserveResult(job.Event.RequestId))
            return false;

        if (mes.Enqueue(mes.Units.FirstOrDefault(unit => unit.Kind == PlcUnitKind.CodeReplace), result, null,
            written => _data.CompleteResult(job, written, saveOffline)))
            return true;

        _data.CompleteResult(job, false, false);
        return false;
    }

    private PlcPortLoop NewPort(PlcPort port, PortConfiguration settings, Channel<PlcEvent> channel) =>
        new(port, settings, Logger, () => Volatile.Read(ref _configuration), _createClient, item => channel.Writer.TryWrite(item));

    private static bool NeedsRestart(PlcPortLoop previous, PortConfiguration next) =>
        PlcConfiguration.Serialize(previous.Configuration) != PlcConfiguration.Serialize(next);

    private async Task ProcessEventsAsync(Channel<PlcEvent> channel)
    {
        await foreach (var item in channel.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            string? archivePath = null;
            try
            {
                if (item is DeviceOrder order)
                {
                    lock (_orderGate)
                        _pendingOrderTriggers[order.UnitId] = order.TriggerId;
                }
                if (item is ProductionData { SaveData: true } production)
                    _data!.SaveProduction(production);
            }
            catch (Exception ex)
            {
                Logger.Error($"写入 PLC 采集数据失败（{item.GetType().Name}）。", ex);
            }

            if (item is CellExit exit)
            {
                PendingCellExit job;
                var archived = false;
                try
                {
                    job = _data!.PrepareExit(exit, Volatile.Read(ref _configuration).MachineNo);
                    archivePath = job.ArchivePath;
                    archived = archivePath != null;
                }
                catch (Exception ex)
                {
                    Logger.Error($"写入 PLC 采集数据失败（{item.GetType().Name}）。", ex);
                    job = new PendingCellExit(exit, null);
                }

                if (!archived)
                {
                    Logger.Warn($"未找到或无法归档电芯编码 {exit.InternalCode} 的暂存数据，尝试按 NG 回写。");
                    try
                    {
                        if (!QueueExit(job, 2, false))
                            Logger.Warn($"电芯出站结果 2 未能排队回写：{exit.RequestId:N}。");
                    }
                    catch (Exception ex)
                    {
                        Logger.Error("排队电芯出站结果失败。", ex);
                    }
                }
            }

            try
            {
                PublishToBus(item, archivePath);
            }
            catch (Exception ex)
            {
                Logger.Error("发布 PLC 消息总线事件失败。", ex);
            }

            foreach (var callback in EventReceived?.GetInvocationList() ?? [])
            {
                try { ((Action<PlcEvent>)callback)(item); }
                catch (Exception ex) { Logger.Error("转发 PLC 事件失败。", ex); }
            }
        }
    }
}
