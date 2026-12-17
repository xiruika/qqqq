using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Serialization;
using Contracts;
using Plugins.MES.Configuration;
using Plugins.MES.Models;
using Plugins.MES.Services;

internal static class Program
{
    private const string Password = "Secret!Pass123";
    private const string BaseUrl = "http://127.0.0.1:9000/";
    internal static readonly List<string> Failures = [];

    private static async Task<int> Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        await RunAllAsync();
        if (Failures.Count == 0)
        {
            Console.WriteLine("PASS: MES HTTP self-check passed.");
            return 0;
        }

        foreach (var failure in Failures)
            Console.WriteLine("FAIL: " + failure);
        return 1;
    }

    private static async Task RunAllAsync()
    {
        await TestPostJsonAsync();
        await TestTimeoutAsync();
        await TestCancellationAsync();
        await TestHttpErrorAsync();
        await TestInvalidJsonAsync();
        await TestNetworkErrorAsync();
        await TestNonBlockingLogAsync();
        await ApiSelfCheck.RunAllAsync(Failures);
        await EndpointFailureSelfCheck.RunAllAsync(Failures);
        await MessageIntegrationSelfCheck.RunAllAsync(Failures);
        await BusinessRulesSelfCheck.RunAllAsync(Failures);
        await ConfigurationSelfCheck.RunAllAsync(Failures);
        await PluginLifecycleSelfCheck.RunAllAsync(Failures);
        PlcSelfCheck.RunAll(Failures);
        CsvLogWriterSelfCheck.Run(Failures);
    }

    private static async Task TestPostJsonAsync()
    {
        HttpRequestMessage? captured = null;
        string? capturedBody = null;
        var logger = new RecordingLogger();
        var handler = new FakeHandler(async (request, cancellationToken) =>
        {
            captured = request;
            capturedBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse(200, "{\"ResultCode\":0,\"Message\":\"ok\",\"Password\":\"Secret!Pass123\",\"token\":\"abc123\"}");
        });
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var request = new UploadRequest
        {
            EquipPcId = "PC-01",
            EquipPcPassword = Password,
            Count = 3,
            Enabled = true,
            MixedCaseField = "X"
        };

        var result = await service.PostJsonAsync<UploadRequest, UploadResponse>(
            "UploadProgram", request, NewConfig(), CancellationToken.None);
        Check(result.Success && result.StatusCode == 200, "POST 成功响应未识别为成功。");
        Check(result.Data?.ResultCode == 0 && result.Data?.Message == "ok", "响应 JSON 反序列化失败。");
        Check(result.RawBody!.Contains("ResultCode"), "未读取响应正文。");
        Check(captured?.Method == HttpMethod.Post, "请求方式不是 POST。");
        Check(captured?.RequestUri?.ToString() == "http://127.0.0.1:9000/api/UploadProgram", "接口地址格式不正确。");
        Check(captured?.Content?.Headers.ContentType?.MediaType == "application/json", "Content-Type 不是 application/json。");
        const string expected =
            "{\"EquipPC_ID\":\"PC-01\",\"EquipPC_Password\":\"Secret!Pass123\",\"Count\":3,\"Enabled\":true,\"MixedCaseField\":\"X\"}";
        Check(capturedBody == expected, "请求 JSON 不是紧凑格式或字段名/类型未保留：" + capturedBody);

        await service.StopAsync();
        var logText = string.Join("\n", logger.Messages);
        Check(logText.Contains("接口=UploadProgram"), "日志缺少接口名称。");
        Check(logText.Contains("地址=http://127.0.0.1:9000/api/UploadProgram"), "日志缺少请求地址。");
        Check(logText.Contains("请求时间="), "日志缺少请求时间。");
        Check(logText.Contains("耗时="), "日志缺少请求耗时。");
        Check(logText.Contains("HTTP状态码=200"), "日志缺少 HTTP 状态码。");
        Check(logText.Contains("结果=成功"), "日志缺少成功标记。");
        Check(logText.Contains("MES业务结果="), "日志缺少 MES 业务结果。");
        Check(!logText.Contains(Password), "日志泄露了密码。");
        Check(!logText.Contains("abc123"), "日志未对 token 脱敏。");
        Check(!logText.Contains("EquipPC_Password"), "日志记录了包含密码的请求 JSON。");
        Check(logText.Contains("***"), "日志未输出脱敏占位符。");
    }

    private static async Task TestTimeoutAsync()
    {
        var logger = new RecordingLogger();
        var handler = new FakeHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return JsonResponse(200, "{}");
        });
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var sw = Stopwatch.StartNew();
        var result = await service.PostJsonAsync<UploadRequest, UploadResponse>(
            "TimeoutTest", new UploadRequest(), NewConfig(timeoutMs: 100), CancellationToken.None);
        sw.Stop();
        Check(!result.Success && result.ErrorMessage?.Contains("超时") == true, "超时未按失败处理。");
        Check(sw.ElapsedMilliseconds < 2000, "超时处理耗时过长。");
        await service.StopAsync();
        Check(string.Join("\n", logger.Messages).Contains("超时"), "超时日志缺少错误信息。");
    }

    private static async Task TestCancellationAsync()
    {
        var handler = new FakeHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return JsonResponse(200, "{}");
        });
        await using var service = new MesService(new RecordingLogger(), handler);
        await service.StartAsync(CancellationToken.None);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var preCanceled = false;
        try
        {
            await service.PostJsonAsync<UploadRequest, UploadResponse>(
                "CancelTest", new UploadRequest(), NewConfig(), canceled.Token);
        }
        catch (OperationCanceledException)
        {
            preCanceled = true;
        }
        Check(preCanceled, "预先取消的 CancellationToken 未生效。");

        var seen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slowHandler = new FakeHandler(async (_, cancellationToken) =>
        {
            seen.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return JsonResponse(200, "{}");
        });
        await using var service2 = new MesService(new RecordingLogger(), slowHandler);
        await service2.StartAsync(CancellationToken.None);
        using var cts = new CancellationTokenSource();
        var pending = service2.PostJsonAsync<UploadRequest, UploadResponse>(
            "CancelTest", new UploadRequest(), NewConfig(), cts.Token);
        await seen.Task.WaitAsync(TimeSpan.FromSeconds(2));
        cts.Cancel();
        var canceledDuringRequest = false;
        try { await pending; } catch (OperationCanceledException) { canceledDuringRequest = true; }
        Check(canceledDuringRequest, "请求进行中取消 CancellationToken 未生效。");
        await service2.StopAsync();
    }

    private static async Task TestHttpErrorAsync()
    {
        var logger = new RecordingLogger();
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(500, "{\"Error\":\"boom\"}")));
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var result = await service.PostJsonAsync<UploadRequest, UploadResponse>(
            "HttpErrorTest", new UploadRequest(), NewConfig(), CancellationToken.None);
        Check(!result.Success && result.StatusCode == 500, "HTTP 非成功状态码未按失败处理。");
        Check(result.RawBody == "{\"Error\":\"boom\"}", "HTTP 错误响应正文未读取。");
        Check(result.ErrorMessage?.Contains("HTTP 500") == true, "HTTP 错误信息不明确。");
        await service.StopAsync();
        var logText = string.Join("\n", logger.Messages);
        Check(logText.Contains("HTTP状态码=500") && logText.Contains("结果=失败"), "HTTP 错误日志不完整。");
    }

    private static async Task TestInvalidJsonAsync()
    {
        var logger = new RecordingLogger();
        var handler = new FakeHandler((_, _) => Task.FromResult(JsonResponse(200, "{\"ResultCode\":")));
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var result = await service.PostJsonAsync<UploadRequest, UploadResponse>(
            "BadJsonTest", new UploadRequest(), NewConfig(), CancellationToken.None);
        Check(!result.Success && result.StatusCode == 200, "错误 JSON 未按失败处理。");
        Check(result.ErrorMessage?.Contains("JSON") == true, "错误 JSON 缺少解析错误信息。");
        Check(result.RawBody == "{\"ResultCode\":", "错误 JSON 未保留响应正文。");
        await service.StopAsync();
        Check(string.Join("\n", logger.Messages).Contains("JSON"), "错误 JSON 日志缺少解析错误信息。");
    }

    private static async Task TestNetworkErrorAsync()
    {
        var logger = new RecordingLogger();
        var handler = new FakeHandler((_, _) => throw new HttpRequestException("connection refused"));
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var result = await service.PostJsonAsync<UploadRequest, UploadResponse>(
            "NetworkErrorTest", new UploadRequest(), NewConfig(), CancellationToken.None);
        Check(!result.Success && result.ErrorMessage?.Contains("无法连接") == true, "网络异常未正确返回失败。");
        await service.StopAsync();
        Check(string.Join("\n", logger.Messages).Contains("connection refused"), "网络异常日志缺少错误信息。");
    }

    private static async Task TestNonBlockingLogAsync()
    {
        var logger = new SlowLogger();
        var handler = new FakeHandler((_, _) =>
            Task.FromResult(JsonResponse(200, "{\"ResultCode\":0,\"Message\":\"ok\",\"Password\":\"\"}")));
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var sw = Stopwatch.StartNew();
        var result = await service.PostJsonAsync<UploadRequest, UploadResponse>(
            "NonBlockingLogTest", new UploadRequest(), NewConfig(), CancellationToken.None);
        sw.Stop();
        Check(result.Success, "日志异步测试请求失败。");
        Check(sw.ElapsedMilliseconds < 200, "日志记录阻塞了请求线程：" + sw.ElapsedMilliseconds + " ms");
        await service.StopAsync();
        Check(logger.Count == 1, "停止服务后未完成日志写入。");
    }

    private static MesConfiguration NewConfig(int timeoutMs = 1000) => new()
    {
        BaseUrl = BaseUrl,
        EquipPcId = "PC-01",
        EquipPcPassword = Password,
        EquipCode = "EQ-01",
        TimeoutMs = timeoutMs
    };

    private static HttpResponseMessage JsonResponse(int statusCode, string body) => new((HttpStatusCode)statusCode)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private static void Check(bool condition, string message)
    {
        if (!condition)
            Failures.Add(message);
    }

    private sealed class UploadRequest
    {
        [JsonPropertyName("EquipPC_ID")] public string EquipPcId { get; set; } = "";
        [JsonPropertyName("EquipPC_Password")] public string EquipPcPassword { get; set; } = "";
        [JsonPropertyName("Count")] public int Count { get; set; }
        [JsonPropertyName("Enabled")] public bool Enabled { get; set; }
        public string? MixedCaseField { get; set; }
    }

    private sealed class UploadResponse
    {
        [JsonPropertyName("ResultCode")] public int ResultCode { get; set; }
        [JsonPropertyName("Message")] public string Message { get; set; } = "";
        [JsonPropertyName("Password")] public string Password { get; set; } = "";
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;
        public FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) => _send = send;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _send(request, cancellationToken);
    }

    private sealed class RecordingLogger : IPluginLogger
    {
        private readonly object _gate = new();
        private readonly List<string> _messages = [];
        public IReadOnlyList<string> Messages { get { lock (_gate) return _messages.ToArray(); } }
        public void Debug(string message) { lock (_gate) _messages.Add(message); }
        public void Info(string message) { lock (_gate) _messages.Add(message); }
        public void Warn(string message) { lock (_gate) _messages.Add(message); }
        public void Error(string message, Exception? exception = null) { lock (_gate) _messages.Add(message); }
    }

    private sealed class SlowLogger : IPluginLogger
    {
        private int _count;
        public int Count => Volatile.Read(ref _count);
        public void Debug(string message) { }
        public void Info(string message) { Thread.Sleep(300); Interlocked.Increment(ref _count); }
        public void Warn(string message) { Thread.Sleep(300); Interlocked.Increment(ref _count); }
        public void Error(string message, Exception? exception = null) { }
    }
}
