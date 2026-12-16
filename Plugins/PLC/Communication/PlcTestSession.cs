using System.IO;
using Contracts;
using global::PLC;

namespace Plugins.PLC;

internal sealed record TestResult(bool Success, bool Connected, string Details);

internal sealed class PlcTestSession(
    Func<string, ConnectionConfiguration, IPluginLogger, IPlcClient> createClient,
    IPluginLogger logger)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IPlcClient? _client;
    private string? _connectedSettings;
    private volatile bool _enabled;

    public void Enable() => _enabled = true;

    public async Task DisableAsync()
    {
        _enabled = false;
        try { await DisconnectAsync().ConfigureAwait(false); }
        catch (Exception ex) { logger.Error("关闭 PLC 通讯测试连接失败。", ex); }
    }

    public Task<TestResult> ConnectAsync(ConnectionConfiguration configuration) =>
        RunAsync(() =>
        {
            ReleaseClient();
            _connectedSettings = PlcConfiguration.Serialize(configuration);
            _client = createClient("通讯测试端口", configuration, logger);
            var client = _client;
            var ok = client.Connect();
            return new TestResult(ok, client.Connected, client.Diagnostics);
        });

    public Task<TestResult> ReconnectAsync(ConnectionConfiguration configuration) =>
        RunAsync(() =>
        {
            var client = MatchingClient(configuration);
            var ok = client.Reconnect();
            return new TestResult(ok, client.Connected, client.Diagnostics);
        });

    public Task<TestResult> DisconnectAsync() =>
        RunAsync(() =>
        {
            ReleaseClient();
            return new TestResult(true, false, "");
        }, allowStopped: true);

    public Task<TestResult> ReadAsync(ConnectionConfiguration configuration, PointConfiguration point) =>
        RunAsync(() =>
        {
            var (client, address) = Ready(configuration, point);
            var ok = client.Read(address, out var values) && values.Length > 0;
            var data = ok
                ? string.Join("，", values.Select(value => $"{PlcCycle.AsText(value)} ({value?.GetType().Name ?? "null"})"))
                : "读取失败";
            return new TestResult(ok, client.Connected, data + "\n" + client.Diagnostics);
        });

    public Task<TestResult> WriteAsync(ConnectionConfiguration configuration, PointConfiguration point, string value) =>
        RunAsync(() =>
        {
            var (client, address) = Ready(configuration, point);
            var ok = client.Write(address, value);
            return new TestResult(ok, client.Connected, client.Diagnostics);
        });

    private (IPlcClient Client, AddrInfo Address) Ready(ConnectionConfiguration configuration, PointConfiguration point)
    {
        var client = MatchingClient(configuration);
        if (!client.Connected)
            throw new InvalidOperationException("测试连接已断开，请先重连。");
        if (!point.IsConfigured)
            throw new InvalidDataException("请填写测试点位。");
        return (client, point.CreateAddress(configuration.PlcType));
    }

    private IPlcClient MatchingClient(ConnectionConfiguration configuration)
    {
        if (_client == null || _connectedSettings != PlcConfiguration.Serialize(configuration))
            throw new InvalidOperationException("请使用当前设置建立测试连接。");
        return _client;
    }

    private async Task<TestResult> RunAsync(Func<TestResult> action, bool allowStopped = false)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_enabled && !allowStopped)
                throw new InvalidOperationException("PLC 插件已停止。");
            return await Task.Run(action).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void ReleaseClient()
    {
        var client = _client;
        _client = null;
        _connectedSettings = null;
        client?.Dispose();
    }
}
