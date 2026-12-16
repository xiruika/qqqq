using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Contracts;
using Contracts.Messages;
using Contracts.Messaging;
using Plugins.MES.Configuration;
using Plugins.MES.Services;

internal static class MessageIntegrationSelfCheck
{
    private const string BaseUrl = "http://127.0.0.1:9000/";
    private const string SuccessJson = """{"Return_Code":"S","Msg":"成功"}""";

    public static async Task RunAllAsync(List<string> failures)
    {
        await TestReceivesMessageAndCallsApiAsync(failures);
        await TestPublishDoesNotWaitForHttpAsync(failures);
        await TestOrderAndBoundedConcurrencyAsync(failures);
        await TestStopCancelsAndStopsReceivingAsync(failures);
        await TestExceptionsDoNotStopWorkerAsync(failures);
        await TestDuplicateMessageUploadsOnceAsync(failures);
        await TestDroppedMessageCanBeRetriedAsync(failures);
    }

    private static async Task TestReceivesMessageAndCallsApiAsync(List<string> failures)
    {
        var logger = new TestLogger();
        var handler = new CapturingHandler((_, _, _) => Task.FromResult(JsonResponse(200, SuccessJson)));
        var config = NewConfig();
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        var bus = new FakeBus();
        var integration = new MesMessageIntegration(
            bus, api, () => config, new MesProcessDataStore(), logger);
        integration.Start();
        try
        {
            var startTime = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
            var message = new EquipmentStateMessage(Guid.NewGuid(), 2, startTime)
            {
                OccurredAt = startTime.AddMinutes(1)
            };

            await bus.PublishAsync(message);
            await WaitUntilAsync(() => handler.RequestCount == 1, "MES 插件未处理 EquipmentStateMessage。");

            var request = handler.Requests.Single();
            Check(failures, request.Url == BaseUrl + "api/StateAndStopReasonUpload",
                "StateAndStopReasonUpload 请求地址错误：" + request.Url);
            Check(failures, request.Method == "POST", "StateAndStopReasonUpload 请求方式不是 POST。");
            using var document = JsonDocument.Parse(request.Body);
            var root = document.RootElement;
            Check(failures, root.GetProperty("EquipPC_ID").GetString() == "PC-01", "请求缺少配置中的 EquipPC_ID。");
            Check(failures, root.GetProperty("EquipPC_Password").GetString() == "Secret!Pass123", "请求缺少配置中的 EquipPC_Password。");
            Check(failures, root.GetProperty("Equip_Code").GetString() == "EQ-01", "请求缺少配置中的 Equip_Code。");
            Check(failures, root.GetProperty("Status").GetInt32() == 2, "请求 Status 未取自消息 State。");
            Check(failures, root.GetProperty("Start_Time").GetString() ==
                    startTime.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture),
                "请求 Start_Time 未取自消息 StartTime。");
            Check(failures, root.GetProperty("Reason_Code").ValueKind == JsonValueKind.Null,
                "缺少停机原因时不应伪造 Reason_Code。");
            Check(failures,
                DateTime.TryParseExact(root.GetProperty("Upload_Time").GetString(), "yyyy/MM/dd HH:mm:ss",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                "请求 Upload_Time 格式错误。");
        }
        finally
        {
            await integration.DisposeAsync();
            await service.StopAsync();
        }
    }

    private static async Task TestPublishDoesNotWaitForHttpAsync(List<string> failures)
    {
        var logger = new TestLogger();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new CapturingHandler(async (_, _, cancellationToken) =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(cancellationToken);
            return JsonResponse(200, SuccessJson);
        });
        var config = NewConfig();
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        var bus = new FakeBus();
        var integration = new MesMessageIntegration(
            bus, api, () => config, new MesProcessDataStore(), logger);
        integration.Start();
        try
        {
            var stopwatch = Stopwatch.StartNew();
            await bus.PublishAsync(new EquipmentStateMessage(Guid.NewGuid(), 1, DateTimeOffset.UtcNow))
                .AsTask().WaitAsync(TimeSpan.FromSeconds(1));
            stopwatch.Stop();
            Check(failures, stopwatch.ElapsedMilliseconds < 200,
                $"HTTP 请求阻塞了消息发布线程：{stopwatch.ElapsedMilliseconds} ms。");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            await integration.DisposeAsync();
            Check(failures, handler.RequestCount == 1, "慢 HTTP 请求期间消息发布结果异常。");
        }
        finally
        {
            release.TrySetResult();
            await integration.DisposeAsync();
            await service.StopAsync();
        }
    }

    private static async Task TestOrderAndBoundedConcurrencyAsync(List<string> failures)
    {
        var logger = new TestLogger();
        var gate = new object();
        var statuses = new List<int>();
        var active = 0;
        var maxActive = 0;
        var handler = new CapturingHandler(async (_, body, cancellationToken) =>
        {
            var current = Interlocked.Increment(ref active);
            lock (gate)
            {
                maxActive = Math.Max(maxActive, current);
                using var document = JsonDocument.Parse(body);
                statuses.Add(document.RootElement.GetProperty("Status").GetInt32());
            }

            try
            {
                await Task.Delay(20, cancellationToken);
                return JsonResponse(200, SuccessJson);
            }
            finally
            {
                Interlocked.Decrement(ref active);
            }
        });
        var config = NewConfig();
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        var bus = new FakeBus();
        var integration = new MesMessageIntegration(
            bus, api, () => config, new MesProcessDataStore(), logger);
        integration.Start();
        try
        {
            var now = DateTimeOffset.UtcNow;
            for (var state = 1; state <= 3; state++)
            {
                await bus.PublishAsync(new EquipmentStateMessage(Guid.NewGuid(), state, now));
            }

            await WaitUntilAsync(() => handler.RequestCount == 3,
                "串行处理未完成 3 条状态消息。");
            await integration.DisposeAsync();
            lock (gate)
            {
                Check(failures, maxActive == 1, $"MES HTTP 出现并发请求：最大并发 {maxActive}。");
                Check(failures, statuses.SequenceEqual([1, 2, 3]),
                    "MES 消息未按到达顺序处理：" + string.Join(",", statuses));
            }
        }
        finally
        {
            await integration.DisposeAsync();
            await service.StopAsync();
        }
    }

    private static async Task TestStopCancelsAndStopsReceivingAsync(List<string> failures)
    {
        var logger = new TestLogger();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new CapturingHandler(async (_, _, cancellationToken) =>
        {
            entered.TrySetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                canceled.TrySetResult();
                throw;
            }

            return JsonResponse(200, SuccessJson);
        });
        var config = NewConfig();
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        var bus = new FakeBus();
        var integration = new MesMessageIntegration(
            bus, api, () => config, new MesProcessDataStore(), logger);
        integration.Start();
        try
        {
            await bus.PublishAsync(new EquipmentStateMessage(Guid.NewGuid(), 3, DateTimeOffset.UtcNow));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));

            await integration.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            Check(failures, canceled.Task.IsCompleted, "插件停止时未取消进行中的 MES HTTP 请求。");

            var requestsBefore = handler.RequestCount;
            await bus.PublishAsync(new EquipmentStateMessage(Guid.NewGuid(), 4, DateTimeOffset.UtcNow));
            await Task.Delay(100);
            Check(failures, handler.RequestCount == requestsBefore, "插件停止后仍处理了新消息。");
            Check(failures, bus.SubscriptionCount == 0, "插件停止后消息订阅未释放。");
        }
        finally
        {
            await integration.DisposeAsync();
            await service.StopAsync();
        }
    }

    private static async Task TestExceptionsDoNotStopWorkerAsync(List<string> failures)
    {
        var logger = new TestLogger();
        var handler = new CapturingHandler((_, _, _) => Task.FromResult(JsonResponse(200, SuccessJson)));
        var config = NewConfig();
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        var bus = new FakeBus();
        var configCalls = 0;
        Func<MesConfiguration> flakyConfiguration = () =>
        {
            if (Interlocked.Increment(ref configCalls) == 1)
                throw new InvalidOperationException("config boom");
            return config;
        };
        var integration = new MesMessageIntegration(
            bus, api, flakyConfiguration, new MesProcessDataStore(), logger);
        integration.Start();
        try
        {
            await bus.PublishAsync(new EquipmentStateMessage(Guid.NewGuid(), 1, DateTimeOffset.UtcNow));
            await WaitUntilAsync(() => logger.Errors.Any(message => message.Contains("config boom")),
                "消息处理异常未被捕获记录。");
            await bus.PublishAsync(new EquipmentStateMessage(Guid.NewGuid(), 2, DateTimeOffset.UtcNow));
            await WaitUntilAsync(() => handler.RequestCount == 1,
                "单条消息异常后后台处理任务停止工作。");
        }
        finally
        {
            await integration.DisposeAsync();
            await service.StopAsync();
        }

        var httpLogger = new TestLogger();
        var attempts = 0;
        var throwingHandler = new CapturingHandler((_, _, _) =>
        {
            if (Interlocked.Increment(ref attempts) == 1)
                throw new HttpRequestException("network boom");
            return Task.FromResult(JsonResponse(200, SuccessJson));
        });
        await using var secondService = new MesService(httpLogger, throwingHandler);
        await secondService.StartAsync(CancellationToken.None);
        var secondApi = new MesApiService(secondService, () => config);
        var secondBus = new FakeBus();
        var secondIntegration = new MesMessageIntegration(
            secondBus, secondApi, () => config, new MesProcessDataStore(), httpLogger);
        secondIntegration.Start();
        try
        {
            await secondBus.PublishAsync(new EquipmentStateMessage(Guid.NewGuid(), 1, DateTimeOffset.UtcNow));
            await secondBus.PublishAsync(new EquipmentStateMessage(Guid.NewGuid(), 2, DateTimeOffset.UtcNow));
            await WaitUntilAsync(() => throwingHandler.RequestCount == 2,
                "HTTP 异常后 MES 消息处理任务停止工作。");
            await secondIntegration.DisposeAsync();
            await secondService.StopAsync();
            Check(failures, httpLogger.Messages.Any(message => message.Contains("无法连接 MES 服务")),
                "HTTP 异常未记录到日志。");
        }
        finally
        {
            await secondIntegration.DisposeAsync();
            await secondService.StopAsync();
        }
    }

    private static async Task TestDuplicateMessageUploadsOnceAsync(List<string> failures)
    {
        var logger = new TestLogger();
        var handler = new CapturingHandler((_, _, _) => Task.FromResult(JsonResponse(200, SuccessJson)));
        var config = NewConfig();
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        var bus = new FakeBus();
        var integration = new MesMessageIntegration(
            bus, api, () => config, new MesProcessDataStore(), logger);
        integration.Start();
        try
        {
            var unit = Guid.NewGuid();
            var message = new EquipmentStateMessage(unit, 2, DateTimeOffset.UtcNow);
            await bus.PublishAsync(message);
            await WaitUntilAsync(() => handler.RequestCount == 1, "首条状态消息未上传。");
            await bus.PublishAsync(message);
            await Task.Delay(100);
            Check(failures, handler.RequestCount == 1, "相同 MessageId 的消息被重复上传。");

            var next = new EquipmentStateMessage(unit, 3, message.StartTime)
            {
                OccurredAt = message.OccurredAt
            };
            await bus.PublishAsync(next);
            await WaitUntilAsync(() => handler.RequestCount == 2,
                "新 MessageId 且状态变化的消息未上传。");
            await bus.PublishAsync(new EquipmentStateMessage(unit, 3, message.StartTime));
            await Task.Delay(100);
            Check(failures, handler.RequestCount == 2, "相同状态的新消息被重复上传。");
        }
        finally
        {
            await integration.DisposeAsync();
            await service.StopAsync();
        }
    }

    private static async Task TestDroppedMessageCanBeRetriedAsync(List<string> failures)
    {
        var logger = new TestLogger();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockFirst = true;
        var handler = new CapturingHandler(async (_, _, cancellationToken) =>
        {
            if (blockFirst)
            {
                blockFirst = false;
                entered.TrySetResult();
                await release.Task.WaitAsync(cancellationToken);
            }

            return JsonResponse(200, SuccessJson);
        });
        var config = NewConfig();
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        var bus = new FakeBus();
        var integration = new MesMessageIntegration(bus, api, () => config, new MesProcessDataStore(), logger);
        integration.Start();
        try
        {
            var unit = Guid.NewGuid();
            var now = DateTimeOffset.UtcNow;
            await bus.PublishAsync(new EquipmentStateMessage(unit, 1, now));
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));

            for (var state = 2; state <= 257; state++)
                await bus.PublishAsync(new EquipmentStateMessage(unit, state, now));
            var dropped = new EquipmentStateMessage(unit, 258, now);
            await bus.PublishAsync(dropped);
            Check(failures, logger.Messages.Any(message => message.Contains("队列已满")),
                "Queue full was not reported.");

            release.TrySetResult();
            await WaitUntilAsync(() => handler.RequestCount == 257,
                "Queued MES messages were not processed.");
            await bus.PublishAsync(dropped);
            await WaitUntilAsync(() => handler.RequestCount == 258,
                "A dropped MES message was remembered as processed and could not be retried.");
        }
        finally
        {
            release.TrySetResult();
            await integration.DisposeAsync();
            await service.StopAsync();
        }
    }

    private static MesConfiguration NewConfig() => new()
    {
        BaseUrl = BaseUrl,
        EquipPcId = "PC-01",
        EquipPcPassword = "Secret!Pass123",
        EquipCode = "EQ-01",
        TimeoutMs = 1000,
        Enabled = true,
        DebugMode = false
    };

    private static HttpResponseMessage JsonResponse(int statusCode, string body) => new((HttpStatusCode)statusCode)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private static async Task WaitUntilAsync(Func<bool> condition, string error)
    {
        var deadline = Stopwatch.StartNew();
        while (!condition())
        {
            if (deadline.Elapsed > TimeSpan.FromSeconds(2))
                throw new TimeoutException(error);
            await Task.Delay(10);
        }
    }

    private static void Check(List<string> failures, bool condition, string message)
    {
        if (!condition)
            failures.Add(message);
    }

    internal sealed class CapturingHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, string, CancellationToken, Task<HttpResponseMessage>> _send;
        private readonly object _gate = new();
        private readonly List<CapturedRequest> _requests = [];
        private int _requestCount;

        public CapturingHandler(Func<HttpRequestMessage, string, CancellationToken, Task<HttpResponseMessage>> send) =>
            _send = send;

        public int RequestCount => Volatile.Read(ref _requestCount);

        public IReadOnlyList<CapturedRequest> Requests
        {
            get { lock (_gate) return _requests.ToArray(); }
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? ""
                : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (_gate)
            {
                _requests.Add(new CapturedRequest(
                    request.RequestUri?.ToString() ?? "",
                    request.Method.Method,
                    body));
            }

            Interlocked.Increment(ref _requestCount);
            return await _send(request, body, cancellationToken);
        }
    }

    internal sealed record CapturedRequest(string Url, string Method, string Body);

    internal sealed class FakeBus : IPluginBus
    {
        private readonly object _gate = new();
        private readonly List<Registration> _registrations = [];

        public int SubscriptionCount
        {
            get { lock (_gate) return _registrations.Count; }
        }

        public IPluginSubscription Subscribe<TMessage>(
            Func<TMessage, MessageContext, CancellationToken, ValueTask> handler,
            BusSubscriptionOptions? options = null)
            where TMessage : class, IPluginMessage
        {
            var registration = new Registration(
                typeof(TMessage),
                typeof(TMessage).GetCustomAttribute<BusTopicAttribute>()?.Topic ?? typeof(TMessage).Name,
                options?.Name ?? typeof(TMessage).Name,
                (message, context, cancellationToken) =>
                    handler((TMessage)message, context, cancellationToken));
            lock (_gate)
                _registrations.Add(registration);
            return new FakeSubscription(this, registration);
        }

        public async ValueTask PublishAsync<TMessage>(
            TMessage message,
            string? correlationId = null,
            CancellationToken cancellationToken = default)
            where TMessage : class, IPluginMessage
        {
            foreach (var registration in Snapshot(typeof(TMessage)))
            {
                await registration.Handler(
                    message,
                    CreateContext(registration, message, correlationId),
                    cancellationToken);
            }
        }

        public bool TryPublish<TMessage>(TMessage message, string? correlationId = null)
            where TMessage : class, IPluginMessage
        {
            var registrations = Snapshot(typeof(TMessage));
            if (registrations.Length == 0)
                return false;
            foreach (var registration in registrations)
            {
                registration.Handler(
                    message,
                    CreateContext(registration, message, correlationId),
                    CancellationToken.None).AsTask().GetAwaiter().GetResult();
            }

            return true;
        }

        private Registration[] Snapshot(Type type)
        {
            lock (_gate)
                return _registrations.Where(registration => registration.MessageType == type).ToArray();
        }

        private static MessageContext CreateContext(
            Registration registration,
            IPluginMessage message,
            string? correlationId) =>
            new(registration.Topic, "test-plc", message.MessageId, message.OccurredAt, correlationId);

        private void Remove(Registration registration)
        {
            lock (_gate)
                _registrations.Remove(registration);
        }

        private sealed record Registration(
            Type MessageType,
            string Topic,
            string Name,
            Func<object, MessageContext, CancellationToken, ValueTask> Handler);

        private sealed class FakeSubscription(FakeBus bus, Registration registration) : IPluginSubscription
        {
            private int _disposed;

            public string Topic => registration.Topic;
            public string Name => registration.Name;

            public ValueTask DisposeAsync()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0)
                    bus.Remove(registration);
                return ValueTask.CompletedTask;
            }
        }
    }

    internal sealed class TestLogger : IPluginLogger
    {
        private readonly object _gate = new();
        private readonly List<string> _messages = [];
        private readonly List<string> _errors = [];

        public IReadOnlyList<string> Messages
        {
            get { lock (_gate) return _messages.ToArray(); }
        }

        public IReadOnlyList<string> Errors
        {
            get { lock (_gate) return _errors.ToArray(); }
        }

        public void Debug(string message) => Add(message);
        public void Info(string message) => Add(message);
        public void Warn(string message) => Add(message);

        public void Error(string message, Exception? exception = null)
        {
            lock (_gate)
            {
                _messages.Add(message + (exception is null ? "" : " " + exception.Message));
                _errors.Add(message + (exception is null ? "" : " " + exception.Message));
            }
        }

        private void Add(string message)
        {
            lock (_gate)
                _messages.Add(message);
        }
    }
}
