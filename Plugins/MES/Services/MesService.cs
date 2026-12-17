using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Contracts;
using Plugins.MES.Configuration;
using Plugins.MES.Models;

namespace Plugins.MES.Services;

internal sealed class MesService : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = null,
        DictionaryKeyPolicy = null,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IPluginLogger _logger;
    private readonly HttpClient _http;
    private readonly CancellationTokenSource _stopCancellation = new();
    private readonly object _gate = new();
    private readonly Channel<LogEntry> _logQueue = Channel.CreateBounded<LogEntry>(
        new BoundedChannelOptions(512)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.DropOldest
        });
    private TaskCompletionSource _idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _logWorker;
    private int _activeOperations;
    private int _connected = 1;
    private bool _stopped;

    public bool IsConnected => Volatile.Read(ref _connected) != 0;

    public MesService(IPluginLogger logger, HttpMessageHandler? handler = null)
    {
        _logger = logger;
        _http = handler is null
            ? new HttpClient { Timeout = Timeout.InfiniteTimeSpan }
            : new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_logWorker is null)
            _logWorker = Task.Run(DrainLogsAsync);
        return Task.CompletedTask;
    }

    public async Task<MesConnectionTestResult> CheckConnectionAsync(
        MesConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var startedAt = DateTimeOffset.Now;
        var stopwatch = Stopwatch.StartNew();
        var url = "未配置/无效地址";
        var stopToken = BeginOperation();
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, stopToken);
        using var timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            linkedCancellation.Token);
        try
        {
            ValidateRequestConfiguration(configuration);
            url = configuration.BaseUrl.Trim();
            timeoutCancellation.CancelAfter(configuration.TimeoutMs);

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await _http.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutCancellation.Token).ConfigureAwait(false);
            SetConnected(true);
            stopwatch.Stop();
            var message = $"MES 服务可访问，HTTP 状态码 {(int)response.StatusCode}。";
            LogRequest(
                "连通性检查",
                url,
                startedAt,
                stopwatch.ElapsedMilliseconds,
                (int)response.StatusCode,
                true,
                null,
                null,
                configuration.EquipPcPassword);
            return new MesConnectionTestResult(true, message);
        }
        catch (OperationCanceledException) when (
            cancellationToken.IsCancellationRequested || stopToken.IsCancellationRequested)
        {
            stopwatch.Stop();
            LogRequest(
                "连通性检查",
                url,
                startedAt,
                stopwatch.ElapsedMilliseconds,
                null,
                false,
                null,
                "请求已取消。",
                configuration.EquipPcPassword);
            throw;
        }
        catch (OperationCanceledException)
        {
            SetConnected(false);
            stopwatch.Stop();
            var message = $"连接 MES 服务超时（{configuration.TimeoutMs} ms）。";
            LogRequest(
                "连通性检查",
                url,
                startedAt,
                stopwatch.ElapsedMilliseconds,
                null,
                false,
                null,
                message,
                configuration.EquipPcPassword);
            return new MesConnectionTestResult(false, message);
        }
        catch (InvalidDataException exception)
        {
            stopwatch.Stop();
            LogRequest(
                "连通性检查",
                url,
                startedAt,
                stopwatch.ElapsedMilliseconds,
                null,
                false,
                null,
                exception.Message,
                configuration.EquipPcPassword);
            return new MesConnectionTestResult(false, exception.Message);
        }
        catch (HttpRequestException exception)
        {
            SetConnected(false);
            stopwatch.Stop();
            var message = $"无法连接 MES 服务：{exception.Message}";
            LogRequest(
                "连通性检查",
                url,
                startedAt,
                stopwatch.ElapsedMilliseconds,
                null,
                false,
                null,
                message,
                configuration.EquipPcPassword);
            return new MesConnectionTestResult(false, message);
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            var message = $"MES 连接检查失败：{exception.Message}";
            LogRequest(
                "连通性检查",
                url,
                startedAt,
                stopwatch.ElapsedMilliseconds,
                null,
                false,
                null,
                message,
                configuration.EquipPcPassword);
            return new MesConnectionTestResult(false, message);
        }
        finally
        {
            EndOperation();
        }
    }

    public async Task<MesHttpResult<TResponse>> PostJsonAsync<TRequest, TResponse>(
        string interfaceName,
        TRequest request,
        MesConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(interfaceName);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(configuration);

        var startedAt = DateTimeOffset.Now;
        var stopwatch = Stopwatch.StartNew();
        var url = "未配置/无效地址";
        var stopToken = BeginOperation();
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, stopToken);
        using var timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            linkedCancellation.Token);
        try
        {
            ValidateRequestConfiguration(configuration);
            url = BuildEndpoint(configuration, interfaceName);
            timeoutCancellation.CancelAfter(configuration.TimeoutMs);

            string json;
            try
            {
                json = JsonSerializer.Serialize(request, JsonOptions);
            }
            catch (Exception exception) when (exception is JsonException or NotSupportedException)
            {
                stopwatch.Stop();
                var error = $"请求 JSON 序列化失败：{exception.Message}";
                LogRequest(
                    interfaceName,
                    url,
                    startedAt,
                    stopwatch.ElapsedMilliseconds,
                    null,
                    false,
                    null,
                    error,
                    configuration.EquipPcPassword);
                return new MesHttpResult<TResponse>(
                    false, null, default, null, error, stopwatch.ElapsedMilliseconds);
            }

            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            using var response = await _http.SendAsync(
                httpRequest,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutCancellation.Token).ConfigureAwait(false);
            SetConnected(true);
            var statusCode = (int)response.StatusCode;
            var body = await response.Content
                .ReadAsStringAsync(timeoutCancellation.Token)
                .ConfigureAwait(false);
            stopwatch.Stop();

            if (!response.IsSuccessStatusCode)
            {
                var error = $"MES 接口返回 HTTP {statusCode}。";
                LogRequest(
                    interfaceName,
                    url,
                    startedAt,
                    stopwatch.ElapsedMilliseconds,
                    statusCode,
                    false,
                    body,
                    error,
                    configuration.EquipPcPassword);
                return new MesHttpResult<TResponse>(
                    false, statusCode, default, body, error, stopwatch.ElapsedMilliseconds)
                {
                    FailureKind = MesHttpFailureKind.HttpError
                };
            }

            TResponse? data;
            try
            {
                data = JsonSerializer.Deserialize<TResponse>(body, JsonOptions);
            }
            catch (Exception exception) when (exception is JsonException or NotSupportedException)
            {
                var error = $"MES 响应 JSON 解析失败：{exception.Message}";
                LogRequest(
                    interfaceName,
                    url,
                    startedAt,
                    stopwatch.ElapsedMilliseconds,
                    statusCode,
                    false,
                    body,
                    error,
                    configuration.EquipPcPassword);
                return new MesHttpResult<TResponse>(
                    false, statusCode, default, body, error, stopwatch.ElapsedMilliseconds)
                {
                    FailureKind = MesHttpFailureKind.InvalidResponse
                };
            }

            LogRequest(
                interfaceName,
                url,
                startedAt,
                stopwatch.ElapsedMilliseconds,
                statusCode,
                true,
                body,
                null,
                configuration.EquipPcPassword);
            return new MesHttpResult<TResponse>(
                true, statusCode, data, body, null, stopwatch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (
            cancellationToken.IsCancellationRequested || stopToken.IsCancellationRequested)
        {
            stopwatch.Stop();
            LogRequest(
                interfaceName,
                url,
                startedAt,
                stopwatch.ElapsedMilliseconds,
                null,
                false,
                null,
                "请求已取消。",
                configuration.EquipPcPassword);
            throw;
        }
        catch (OperationCanceledException)
        {
            SetConnected(false);
            stopwatch.Stop();
            var error = $"MES 请求超时（{configuration.TimeoutMs} ms）。";
            LogRequest(
                interfaceName,
                url,
                startedAt,
                stopwatch.ElapsedMilliseconds,
                null,
                false,
                null,
                error,
                configuration.EquipPcPassword);
            return new MesHttpResult<TResponse>(
                false, null, default, null, error, stopwatch.ElapsedMilliseconds)
            {
                FailureKind = MesHttpFailureKind.Timeout
            };
        }
        catch (InvalidDataException exception)
        {
            stopwatch.Stop();
            LogRequest(
                interfaceName,
                url,
                startedAt,
                stopwatch.ElapsedMilliseconds,
                null,
                false,
                null,
                exception.Message,
                configuration.EquipPcPassword);
            return new MesHttpResult<TResponse>(
                false, null, default, null, exception.Message, stopwatch.ElapsedMilliseconds);
        }
        catch (HttpRequestException exception)
        {
            SetConnected(false);
            stopwatch.Stop();
            var error = $"无法连接 MES 服务：{exception.Message}";
            LogRequest(
                interfaceName,
                url,
                startedAt,
                stopwatch.ElapsedMilliseconds,
                null,
                false,
                null,
                error,
                configuration.EquipPcPassword);
            return new MesHttpResult<TResponse>(
                false, null, default, null, error, stopwatch.ElapsedMilliseconds)
            {
                FailureKind = MesHttpFailureKind.Transport
            };
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            var error = $"MES 请求失败：{exception.Message}";
            LogRequest(
                interfaceName,
                url,
                startedAt,
                stopwatch.ElapsedMilliseconds,
                null,
                false,
                null,
                error,
                configuration.EquipPcPassword);
            return new MesHttpResult<TResponse>(
                false, null, default, null, error, stopwatch.ElapsedMilliseconds);
        }
        finally
        {
            EndOperation();
        }
    }

    public async Task StopAsync()
    {
        Task idle;
        lock (_gate)
        {
            if (_stopped)
                return;
            _stopped = true;
            _stopCancellation.Cancel();
            idle = _activeOperations == 0 ? Task.CompletedTask : _idle.Task;
        }

        try
        {
            await idle.ConfigureAwait(false);
            _logQueue.Writer.TryComplete();
            if (_logWorker is not null)
                await _logWorker.ConfigureAwait(false);
        }
        finally
        {
            _http.Dispose();
            _stopCancellation.Dispose();
        }
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    private CancellationToken BeginOperation()
    {
        lock (_gate)
        {
            if (_stopped)
                throw new InvalidOperationException("MES 服务已停止。");
            if (_activeOperations++ == 0)
                _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return _stopCancellation.Token;
        }
    }

    private void EndOperation()
    {
        lock (_gate)
        {
            if (--_activeOperations == 0)
                _idle.TrySetResult();
        }
    }

    private static void ValidateRequestConfiguration(MesConfiguration configuration)
    {
        configuration.Validate(requireCredentials: false);
        if (string.IsNullOrWhiteSpace(configuration.BaseUrl))
            throw new InvalidDataException("未配置 MES 服务地址。");
    }

    private void SetConnected(bool connected) => Volatile.Write(ref _connected, connected ? 1 : 0);

    private static string BuildEndpoint(MesConfiguration configuration, string interfaceName)
    {
        var trimmedBaseUrl = configuration.BaseUrl.Trim().TrimEnd('/');
        if (trimmedBaseUrl.EndsWith("/api", StringComparison.OrdinalIgnoreCase))
            trimmedBaseUrl = trimmedBaseUrl[..^4];
        var path = MesConfiguration.NormalizeEndpointPath(configuration.GetEndpointPath(interfaceName));
        return trimmedBaseUrl + path;
    }

    private void LogRequest(
        string interfaceName,
        string url,
        DateTimeOffset startedAt,
        long elapsedMs,
        int? statusCode,
        bool success,
        string? businessResult,
        string? error,
        string? password)
    {
        var resultText = MesLogSanitizer.Sanitize(businessResult, password);
        var errorText = string.IsNullOrEmpty(error)
            ? ""
            : "，错误=" + MesLogSanitizer.Sanitize(error, password);
        var message =
            $"MES 请求：接口={MesLogSanitizer.Sanitize(interfaceName, password)}，" +
            $"地址={MesLogSanitizer.Sanitize(url, password)}，" +
            $"请求时间={startedAt:yyyy-MM-dd HH:mm:ss.fff}，" +
            $"耗时={elapsedMs} ms，" +
            $"HTTP状态码={(statusCode is null ? "无" : statusCode.Value.ToString())}，" +
            $"结果={(success ? "成功" : "失败")}，" +
            $"MES业务结果={resultText}{errorText}";
        _logQueue.Writer.TryWrite(new LogEntry(!success, message));
    }

    private async Task DrainLogsAsync()
    {
        try
        {
            await foreach (var entry in _logQueue.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                try
                {
                    if (entry.Warning)
                        _logger.Warn(entry.Message);
                    else
                        _logger.Info(entry.Message);
                }
                catch (Exception)
                {
                    // 宿主日志失败不能影响 MES 请求。
                }
            }
        }
        catch (Exception)
        {
            // 停止时取消读取不视为错误。
        }
    }

    private readonly record struct LogEntry(bool Warning, string Message);
}
