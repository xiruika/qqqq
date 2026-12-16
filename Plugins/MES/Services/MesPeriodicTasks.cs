using Contracts;
using Plugins.MES.Configuration;
using Plugins.MES.Models;

namespace Plugins.MES.Services;

/// <summary>由 MES 插件管理的两个独立周期任务：Heartbeat 与 ProcessDataUpload。</summary>
internal sealed class MesPeriodicTasks : IAsyncDisposable
{
    private readonly MesApiService _api;
    private readonly Func<MesConfiguration> _configuration;
    private readonly Func<bool> _isConnected;
    private readonly MesProcessDataStore _processData;
    private readonly IPluginLogger _logger;
    private readonly object _gate = new();
    private readonly CancellationTokenSource _stop = new();
    private Task? _heartbeatTask;
    private Task? _processDataTask;
    private bool _started;
    private bool _disposed;

    public MesPeriodicTasks(
        MesApiService api,
        Func<MesConfiguration> configuration,
        Func<bool> isConnected,
        MesProcessDataStore processData,
        IPluginLogger logger)
    {
        _api = api;
        _configuration = configuration;
        _isConnected = isConnected;
        _processData = processData;
        _logger = logger;
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_started || _disposed)
                return;
            _started = true;
            var token = _stop.Token;
            _heartbeatTask = Task.Run(() => RunHeartbeatAsync(token));
            _processDataTask = Task.Run(() => RunProcessDataAsync(token));
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task?[] tasks;
        lock (_gate)
        {
            if (_disposed)
                return;
            _disposed = true;
            _stop.Cancel();
            tasks = [_heartbeatTask, _processDataTask];
        }

        try
        {
            await Task.WhenAll(tasks.Where(task => task is not null).Select(task => task!))
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logger.Error("等待 MES 周期任务停止失败。", exception);
        }
        finally
        {
            _stop.Dispose();
        }
    }

    private async Task RunHeartbeatAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var configuration = _configuration().Copy();
                if (configuration.Enabled && configuration.HeartbeatEnabled &&
                    configuration.GetMissingFields().Count == 0)
                {
                    try
                    {
                        var request = MesRequestFactory.CreateHeartbeat(configuration, _isConnected());
                        var result = await _api.HeartbeatAsync(request, cancellationToken).ConfigureAwait(false);
                        LogFailure("Heartbeat", result);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }
                    catch (Exception exception)
                    {
                        _logger.Error("MES Heartbeat 周期任务执行异常。", exception);
                    }
                }

                var delay = TimeSpan.FromMilliseconds(Math.Max(100, _configuration().HeartbeatIntervalMs));
                if (!await DelayAsync(delay, cancellationToken).ConfigureAwait(false))
                    return;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _logger.Error("MES Heartbeat 周期任务异常退出。", exception);
        }
    }

    private async Task RunProcessDataAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var configuration = _configuration().Copy();
                var parameters = _processData.Snapshot();
                if (configuration.Enabled && configuration.ProcessDataUploadEnabled &&
                    parameters.Length > 0 && configuration.GetMissingFields().Count == 0)
                {
                    try
                    {
                        var request = MesRequestFactory.CreateProcessDataUpload(configuration, parameters);
                        var result = await _api.ProcessDataUploadAsync(request, cancellationToken).ConfigureAwait(false);
                        LogFailure("ProcessDataUpload", result);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }
                    catch (Exception exception)
                    {
                        _logger.Error("MES ProcessDataUpload 周期任务执行异常。", exception);
                    }
                }

                var delay = TimeSpan.FromMilliseconds(Math.Max(100, _configuration().ProcessDataUploadIntervalMs));
                if (!await DelayAsync(delay, cancellationToken).ConfigureAwait(false))
                    return;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            _logger.Error("MES ProcessDataUpload 周期任务异常退出。", exception);
        }
    }

    private static async Task<bool> DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private void LogFailure<TResponse>(string interfaceName, MesApiResult<TResponse> result)
    {
        if (result.IsSuccess || result.IsCanceled)
            return;

        var error = result.ErrorMessage ??
            result.Message ??
            string.Join("；", result.ValidationErrors);
        _logger.Warn(
            $"MES {interfaceName} 周期上传失败：状态={result.Status}，" +
            $"返回码={result.ReturnCode}，原因={error}。");
    }
}
