using System.Collections.Concurrent;
using System.Diagnostics;
using Contracts;

namespace Plugins.PLC;

public enum PlcConnectionState { Stopped, Connecting, Disconnected, Connected }

public sealed record PlcPortStatus(PlcConnectionState State, int PendingFeedback);

internal sealed class PlcPortLoop
{
    private readonly PlcPort _port;
    private readonly IPluginLogger _logger;
    private readonly Func<PlcConfiguration> _settings;
    private readonly Func<string, ConnectionConfiguration, IPluginLogger, IPlcClient> _createClient;
    private readonly Action<PlcEvent> _publish;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentQueue<Feedback> _feedback = new();
    private readonly object _feedbackGate = new();
    private readonly ScanMatcher? _scanner;
    private Task? _worker;
    private bool _accepting;
    private volatile PlcConnectionState _state;

    public PlcPortLoop(PlcPort port, PortConfiguration configuration, IPluginLogger logger,
        Func<PlcConfiguration> settings, Func<string, ConnectionConfiguration, IPluginLogger, IPlcClient> createClient,
        Action<PlcEvent> publish)
    {
        _port = port;
        Configuration = configuration;
        _logger = logger;
        _settings = settings;
        _createClient = createClient;
        _publish = publish;
        Units = configuration.Units.Select(config => new PlcUnit(config, configuration.Connection.PlcType)).ToArray();
        _scanner = port == PlcPort.Signal ? new ScanMatcher() : null;
    }

    public PortConfiguration Configuration { get; }
    public IReadOnlyList<PlcUnit> Units { get; }
    public PlcPortStatus Status => new(_state, _feedback.Count);

    public PlcUnit? FindScan(int device, PlcScanType scanType)
    {
        var kind = scanType < PlcScanType.None ? PlcUnitKind.CompInstall : PlcUnitKind.ScanSignal;
        return Units.FirstOrDefault(unit => unit.Kind == kind && unit.DeviceId == device && unit.ScanType == scanType);
    }

    public bool AcceptBarcode(int device, string barcode)
    {
        lock (_feedbackGate)
        {
            if (!_accepting || _scanner == null)
                return false;
            _scanner.Submit(device, barcode, DateTimeOffset.UtcNow);
            return true;
        }
    }

    public bool Enqueue(PlcUnit? unit, int result, string[]? data, Action<bool>? completion = null)
    {
        lock (_feedbackGate)
        {
            if (!_accepting || unit is not { Enabled: true })
                return false;
            _feedback.Enqueue(new Feedback(unit, result.ToString(System.Globalization.CultureInfo.InvariantCulture),
                data?.ToArray(), completion));
            return true;
        }
    }

    public void Start()
    {
        if (!Configuration.PollEnabled)
            return;
        lock (_feedbackGate)
        {
            _accepting = true;
            _worker = Task.Run(RunAsync);
        }
    }

    public async Task StopAsync(PlcPortLoop? replacement = null)
    {
        lock (_feedbackGate)
            _accepting = false;
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_worker != null)
            await _worker.ConfigureAwait(false);
        _stop.Dispose();

        if (_scanner?.Pending > 0)
            _logger.Info($"{_port} 停止时还有 {_scanner.Pending} 个待匹配扫码触发。");

        var canTransfer = replacement is { Configuration.PollEnabled: true } &&
            PlcConfiguration.Serialize(Configuration.Connection) == PlcConfiguration.Serialize(replacement.Configuration.Connection);
        var cancelled = 0;
        while (_feedback.TryDequeue(out var feedback))
        {
            var target = canTransfer ? replacement!.Units.FirstOrDefault(unit => unit.Id == feedback.Unit.Id) : null;
            if (target is { Enabled: true } &&
                PlcConfiguration.Serialize(target.Config) == PlcConfiguration.Serialize(feedback.Unit.Config))
            {
                replacement!._feedback.Enqueue(feedback with { Unit = target });
            }
            else
            {
                cancelled++;
                Complete(feedback, false);
            }
        }
        if (cancelled > 0)
            _logger.Warn($"{_port} 停止后取消了 {cancelled} 条尚未写入的反馈。");
    }

    private async Task RunAsync()
    {
        var token = _stop.Token;
        IPlcClient? client = null;
        PlcCycle? cycle = null;
        var connectAttempted = false;
        var failedAttempts = 0;
        var loops = 0;
        double elapsedTotal = 0;
        var okTotal = 0;
        var ngTotal = 0;
        var lastAttempt = 0L;

        try
        {
            while (!token.IsCancellationRequested)
            {
                var started = Stopwatch.GetTimestamp();
                var now = DateTimeOffset.UtcNow;
                var connected = IsConnected(client);
                if (!connected && _state == PlcConnectionState.Connected)
                    _logger.Warn($"{_port} PLC 已断线，未处理的反馈保留在队列中。");
                if (!connected && (lastAttempt == 0 || Stopwatch.GetElapsedTime(lastAttempt).TotalMilliseconds > 200))
                {
                    _state = PlcConnectionState.Connecting;
                    string? error = null;
                    try
                    {
                        if (client == null)
                        {
                            client = _createClient(_port == PlcPort.Signal ? "Com_Signal" : "Com_Mes", Configuration.Connection, _logger);
                            cycle = new PlcCycle(client, _logger, Publish);
                        }
                        if (connectAttempted)
                            client.Reconnect();
                        else
                        {
                            connectAttempted = true;
                            client.Connect();
                        }
                    }
                    catch (Exception ex)
                    {
                        error = ex.GetBaseException().Message;
                    }

                    lastAttempt = Stopwatch.GetTimestamp();
                    if (IsConnected(client))
                    {
                        connected = true;
                        _logger.Info($"{_port} PLC 已连接。");
                        failedAttempts = 0;
                    }
                    else
                    {
                        failedAttempts++;
                        if (failedAttempts == 1 || failedAttempts % 50 == 0)
                            _logger.Warn($"{_port} PLC 连接失败（{failedAttempts} 次）{(error == null ? "。" : $"：{error}")}");
                    }
                }

                if (cycle != null && connected)
                {
                    _state = PlcConnectionState.Connected;
                    cycle.Settings = _settings();
                    cycle.Now = now;
                    var ok = 0;
                    var ng = 0;

                    foreach (var unit in Units)
                    {
                        if (token.IsCancellationRequested)
                            break;
                        if (!unit.Enabled)
                            continue;

                        try
                        {
                            if (unit.Poll(cycle)) ok++;
                            else ng++;
                        }
                        catch (Exception ex)
                        {
                            ng++;
                            _logger.Error($"{_port} / {unit.Name} 轮询失败。", ex);
                        }
                    }

                    MatchScans(now);

                    // Drain the feedback present after this poll. New arrivals go into the next cycle.
                    var available = _feedback.Count;
                    for (var index = 0; index < available && !token.IsCancellationRequested &&
                        IsConnected(client) && _feedback.TryDequeue(out var feedback); index++)
                    {
                        var written = false;
                        try
                        {
                            written = feedback.Unit.WriteBack(cycle, feedback.Result, feedback.Data);
                        }
                        catch (Exception ex)
                        {
                            _logger.Error($"{_port} / {feedback.Unit.Name} 回写异常。", ex);
                        }
                        finally
                        {
                            if (!written)
                                _logger.Warn($"{_port} / {feedback.Unit.Name} 回写失败，结果 {feedback.Result}。");
                            Complete(feedback, written);
                        }
                    }

                    if (Configuration.EnableCycleLog)
                    {
                        loops++;
                        elapsedTotal += Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                        okTotal += ok;
                        ngTotal += ng;
                        if (loops == 10)
                        {
                            _logger.Debug($"{_port} 近 10 圈平均 {elapsedTotal / loops:F1} ms，OK {okTotal} / NG {ngTotal}。");
                            loops = okTotal = ngTotal = 0;
                            elapsedTotal = 0;
                        }
                    }
                }
                else
                {
                    _state = PlcConnectionState.Disconnected;
                    MatchScans(now);
                }

                var sleep = TimeSpan.FromMilliseconds(Configuration.CycleTime) - Stopwatch.GetElapsedTime(started);
                if (sleep > TimeSpan.Zero)
                    await Task.Delay(sleep, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        finally
        {
            try { client?.Dispose(); }
            catch (Exception ex) { _logger.Error($"{_port} 关闭 PLC 连接失败。", ex); }
            _state = PlcConnectionState.Stopped;
        }
    }

    private void MatchScans(DateTimeOffset now) =>
        _scanner?.Match(now, FindScan, unit =>
        {
            if (Enqueue(unit, 3, []))
                _logger.Warn($"{unit.Name} 扫码超时，已排队回写 3。");
        }, _publish);

    private void Publish(PlcEvent item)
    {
        if (item is ScanRequested signal)
            _scanner?.Submit(signal);

        _publish(item);
    }

    private void Complete(Feedback feedback, bool result)
    {
        if (feedback.Completion == null)
            return;
        try { feedback.Completion(result); }
        catch (Exception ex) { _logger.Error($"{_port} 处理回写完成事件失败。", ex); }
    }

    private static bool IsConnected(IPlcClient? client)
    {
        try { return client?.Connected == true; }
        catch (Exception) { return false; }
    }

    private sealed record Feedback(PlcUnit Unit, string Result, string[]? Data, Action<bool>? Completion);
}
