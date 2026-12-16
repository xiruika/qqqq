using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Contracts.Messages;
using Plugins.MES.Configuration;
using Plugins.MES.Models;
using Plugins.MES.Models.Api;
using Plugins.MES.Services;

internal static class BusinessRulesSelfCheck
{
    private const string BaseUrl = "http://127.0.0.1:9000/";
    private const string SuccessJson = """{"Return_Code":"S","Msg":"成功"}""";

    public static async Task RunAllAsync(List<string> failures)
    {
        await TestExcelDefaultPeriodicTasksAsync(failures);
        await TestPeriodicRecoveryAndNoOverlapAsync(failures);
        await TestHeartbeatOnlineStateAsync(failures);
        await TestStateChangeOnlyAsync(failures);
        await TestAlarmChangeOnlyAsync(failures);
        await TestFileUploadOnlyAfterSuccessMessageAsync(failures);
        await TestResultClassificationAsync(failures);
        await TestValidationFailureStopsDependentActionAsync(failures);
    }

    private static async Task TestExcelDefaultPeriodicTasksAsync(List<string> failures)
    {
        var defaults = new MesConfiguration();
        Check(failures, defaults.HeartbeatEnabled && defaults.HeartbeatIntervalMs == 10000,
            "Heartbeat 默认应为启用且周期 10000 ms。");
        Check(failures,
            defaults.ProcessDataUploadEnabled && defaults.ProcessDataUploadIntervalMs == 5000,
            "ProcessDataUpload 默认应为启用且周期 5000 ms。");

        var logger = new MessageIntegrationSelfCheck.TestLogger();
        var started = Stopwatch.StartNew();
        var records = new ConcurrentQueue<(string Path, long ElapsedMs, string Body)>();
        var handler = new MessageIntegrationSelfCheck.CapturingHandler((request, body, _) =>
        {
            records.Enqueue((request.RequestUri!.AbsolutePath, started.ElapsedMilliseconds, body));
            return Task.FromResult(JsonResponse(200, SuccessJson));
        });
        var config = NewConfig();
        var store = new MesProcessDataStore();
        store.Update(new ProcessDataSnapshotMessage(Guid.NewGuid(),
            [new ProcessDataParameterMessage("Param1", "123")]));
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        var tasks = new MesPeriodicTasks(api, () => config, () => true, store, logger);
        tasks.Start();
        try
        {
            await WaitUntilAsync(() =>
                    records.Count(record => record.Path.EndsWith("/Heartbeat")) >= 2 &&
                    records.Count(record => record.Path.EndsWith("/ProcessDataUpload")) >= 2,
                "默认周期任务未在 16 秒内各产生两次请求。", 16000);

            var heartbeats = records
                .Where(record => record.Path.EndsWith("/Heartbeat"))
                .OrderBy(record => record.ElapsedMs)
                .ToArray();
            var processData = records
                .Where(record => record.Path.EndsWith("/ProcessDataUpload"))
                .OrderBy(record => record.ElapsedMs)
                .ToArray();
            var heartbeatGap = heartbeats[1].ElapsedMs - heartbeats[0].ElapsedMs;
            var processGap = processData[1].ElapsedMs - processData[0].ElapsedMs;
            Check(failures, heartbeatGap is >= 9000 and <= 13500,
                $"Heartbeat 周期不是 10 秒：实际间隔 {heartbeatGap} ms。");
            Check(failures, processGap is >= 4500 and <= 8000,
                $"ProcessDataUpload 周期不是 5 秒：实际间隔 {processGap} ms。");

            using var heartbeatBody = JsonDocument.Parse(heartbeats[0].Body);
            Check(failures, heartbeatBody.RootElement.GetProperty("Is_Online").GetBoolean(),
                "Heartbeat 在线状态字段错误。");
            using var processBody = JsonDocument.Parse(processData[0].Body);
            var param = processBody.RootElement.GetProperty("Param_List")[0];
            Check(failures,
                param.GetProperty("Param_Code").GetString() == "Param1" &&
                param.GetProperty("Param_Value").GetString() == "123",
                "ProcessDataUpload 未使用最新过程参数快照。");
        }
        finally
        {
            await tasks.DisposeAsync();
            var requestCount = handler.RequestCount;
            await Task.Delay(250);
            Check(failures, handler.RequestCount == requestCount, "周期任务停止后仍继续发送请求。");
            await service.StopAsync();
        }
    }

    private static async Task TestPeriodicRecoveryAndNoOverlapAsync(List<string> failures)
    {
        var logger = new MessageIntegrationSelfCheck.TestLogger();
        var config = NewConfig();
        config.HeartbeatIntervalMs = 100;
        config.ProcessDataUploadIntervalMs = 100;
        var store = new MesProcessDataStore();
        store.Update(new ProcessDataSnapshotMessage(Guid.NewGuid(),
            [new ProcessDataParameterMessage("Param1", "123")]));

        var heartbeatAttempts = 0;
        var processAttempts = 0;
        var heartbeatActive = 0;
        var processActive = 0;
        var heartbeatMax = 0;
        var processMax = 0;
        var handler = new MessageIntegrationSelfCheck.CapturingHandler(async (request, body, cancellationToken) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/Heartbeat"))
            {
                var active = Interlocked.Increment(ref heartbeatActive);
                UpdateMax(ref heartbeatMax, active);
                try
                {
                    if (Interlocked.Increment(ref heartbeatAttempts) == 1)
                        throw new HttpRequestException("simulated heartbeat failure");
                    return JsonResponse(200, SuccessJson);
                }
                finally
                {
                    Interlocked.Decrement(ref heartbeatActive);
                }
            }

            var process = Interlocked.Increment(ref processActive);
            UpdateMax(ref processMax, process);
            try
            {
                Interlocked.Increment(ref processAttempts);
                await Task.Delay(20, cancellationToken);
                return JsonResponse(200, SuccessJson);
            }
            finally
            {
                Interlocked.Decrement(ref processActive);
            }
        });

        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        var tasks = new MesPeriodicTasks(api, () => config, () => service.IsConnected, store, logger);
        tasks.Start();
        try
        {
            await WaitUntilAsync(() => heartbeatAttempts >= 3 && processAttempts >= 3,
                "周期任务在单次 HTTP 异常后停止执行。", 4000);
            Check(failures, Volatile.Read(ref heartbeatMax) == 1,
                "Heartbeat 请求出现重叠执行。");
            Check(failures, Volatile.Read(ref processMax) == 1,
                "ProcessDataUpload 请求出现重叠执行。");
        }
        finally
        {
            await tasks.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
            await service.StopAsync();
        }
    }

    private static async Task TestHeartbeatOnlineStateAsync(List<string> failures)
    {
        var logger = new MessageIntegrationSelfCheck.TestLogger();
        var config = NewConfig();
        config.HeartbeatIntervalMs = 100;
        config.ProcessDataUploadEnabled = false;
        var attempts = 0;
        var onlineValues = new ConcurrentQueue<bool>();
        var handler = new MessageIntegrationSelfCheck.CapturingHandler(async (request, body, _) =>
        {
            using var document = JsonDocument.Parse(body);
            onlineValues.Enqueue(document.RootElement.GetProperty("Is_Online").GetBoolean());
            if (Interlocked.Increment(ref attempts) == 1)
                throw new HttpRequestException("simulated heartbeat failure");
            return JsonResponse(200, SuccessJson);
        });
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        var tasks = new MesPeriodicTasks(
            api, () => config, () => service.IsConnected, new MesProcessDataStore(), logger);
        tasks.Start();
        try
        {
            await WaitUntilAsync(() => attempts >= 3,
                "Heartbeat 未在首次失败后继续执行。", 3000);
            Check(failures, onlineValues.Contains(false) && onlineValues.Contains(true),
                "Heartbeat 在线状态未随连接结果变化。");
        }
        finally
        {
            await tasks.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
            await service.StopAsync();
        }
    }

    private static async Task TestStateChangeOnlyAsync(List<string> failures)
    {
        var logger = new MessageIntegrationSelfCheck.TestLogger();
        var handler = new MessageIntegrationSelfCheck.CapturingHandler((_, _, _) =>
            Task.FromResult(JsonResponse(200, SuccessJson)));
        var config = NewConfig();
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        var bus = new MessageIntegrationSelfCheck.FakeBus();
        var integration = new MesMessageIntegration(
            bus, api, () => config, new MesProcessDataStore(), logger);
        integration.Start();
        try
        {
            var unit = Guid.NewGuid();
            var now = DateTimeOffset.Now;
            await bus.PublishAsync(new EquipmentStateMessage(unit, 2, now));
            await WaitUntilAsync(() => handler.RequestCount == 1, "首次状态变化未上传。");
            await bus.PublishAsync(new EquipmentStateMessage(unit, 2, now.AddSeconds(1)));
            await bus.PublishAsync(new EquipmentStateMessage(unit, 2, now.AddSeconds(2)));
            await Task.Delay(100);
            Check(failures, handler.RequestCount == 1, "状态未变化时重复上传了状态。");

            await bus.PublishAsync(new EquipmentStateMessage(unit, 3, now.AddSeconds(3)));
            await WaitUntilAsync(() => handler.RequestCount == 2, "状态变化时未触发上传。");
            await bus.PublishAsync(new EquipmentStateMessage(unit, 3, now.AddSeconds(4)));
            await Task.Delay(100);
            Check(failures, handler.RequestCount == 2, "状态未变化时再次上传了状态。");
        }
        finally
        {
            await integration.DisposeAsync();
            await service.StopAsync();
        }
    }

    private static async Task TestAlarmChangeOnlyAsync(List<string> failures)
    {
        var logger = new MessageIntegrationSelfCheck.TestLogger();
        var handler = new MessageIntegrationSelfCheck.CapturingHandler((_, _, _) =>
            Task.FromResult(JsonResponse(200, SuccessJson)));
        var config = NewConfig();
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        var bus = new MessageIntegrationSelfCheck.FakeBus();
        var integration = new MesMessageIntegration(
            bus, api, () => config, new MesProcessDataStore(), logger);
        integration.Start();
        try
        {
            var unit = Guid.NewGuid();
            await bus.PublishAsync(new AlarmStateMessage(unit, "A001", 1));
            await WaitUntilAsync(() => handler.RequestCount == 1, "报警发生未触发上传。");
            await bus.PublishAsync(new AlarmStateMessage(unit, "A001", 1));
            await Task.Delay(100);
            Check(failures, handler.RequestCount == 1, "报警状态未变化时重复上传。");

            await bus.PublishAsync(new AlarmStateMessage(unit, "A001", 0));
            await WaitUntilAsync(() => handler.RequestCount == 2, "报警解除未触发上传。");
            await bus.PublishAsync(new AlarmStateMessage(unit, "A001", 0));
            await Task.Delay(100);
            Check(failures, handler.RequestCount == 2, "报警解除状态未变化时重复上传。");

            var firstRequest = handler.Requests[0];
            Check(failures, firstRequest.Url == BaseUrl + "api/AlarmUpload",
                "AlarmUpload 请求地址错误。");
            using var body = JsonDocument.Parse(firstRequest.Body);
            var item = body.RootElement.GetProperty("Alarm_List")[0];
            Check(failures,
                item.GetProperty("Alarm_Value").GetInt32() == 1 &&
                item.GetProperty("Alarm_Code").GetString() == "A001" &&
                !string.IsNullOrWhiteSpace(item.GetProperty("Start_Time").GetString()),
                "AlarmUpload 报文映射错误。");
        }
        finally
        {
            await integration.DisposeAsync();
            await service.StopAsync();
        }
    }

    private static async Task TestFileUploadOnlyAfterSuccessMessageAsync(List<string> failures)
    {
        var logger = new MessageIntegrationSelfCheck.TestLogger();
        var handler = new MessageIntegrationSelfCheck.CapturingHandler((_, _, _) =>
            Task.FromResult(JsonResponse(200, SuccessJson)));
        var config = NewConfig();
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        var bus = new MessageIntegrationSelfCheck.FakeBus();
        var integration = new MesMessageIntegration(
            bus, api, () => config, new MesProcessDataStore(), logger);
        integration.Start();
        try
        {
            Check(failures, handler.RequestCount == 0,
                "FTP 上传完成消息到达前不应调用 File_PathUpload。");
            var collectTime = new DateTimeOffset(2026, 2, 3, 4, 5, 6, TimeSpan.Zero);
            await bus.PublishAsync(new FileUploadSucceededMessage(
                "WIP001", 0, "/ccd/2026/", "ccd.csv", collectTime));
            await WaitUntilAsync(() => handler.RequestCount == 1,
                "FTP 文件上传成功后未触发 File_PathUpload。");
            var request = handler.Requests[0];
            Check(failures, request.Url == BaseUrl + "api/File_PathUpload",
                "File_PathUpload 请求地址错误。");
            using var body = JsonDocument.Parse(request.Body);
            var product = body.RootElement.GetProperty("Product_List")[0];
            Check(failures,
                product.GetProperty("Wip_Code").GetString() == "WIP001" &&
                product.GetProperty("Passed").GetInt32() == 0 &&
                product.GetProperty("File_Path").GetString() == "/ccd/2026/" &&
                product.GetProperty("File_Name").GetString() == "ccd.csv" &&
                !string.IsNullOrWhiteSpace(product.GetProperty("Collect_Time").GetString()),
                "File_PathUpload 报文映射错误。");
        }
        finally
        {
            await integration.DisposeAsync();
            await service.StopAsync();
        }
    }

    private static async Task TestResultClassificationAsync(List<string> failures)
    {
        var logger = new MessageIntegrationSelfCheck.TestLogger();
        var busy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new MessageIntegrationSelfCheck.CapturingHandler(async (request, _, cancellationToken) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/Heartbeat"))
                return JsonResponse(200, SuccessJson);
            if (path.EndsWith("/LoginCheck"))
                return JsonResponse(200, """{"Return_Code":"E2106","Msg":"密码不正确"}""");
            if (path.EndsWith("/RawMaterialFeedingCheck"))
                return JsonResponse(500, """{"Msg":"error"}""");
            if (path.EndsWith("/WIPFeedingCheck"))
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return JsonResponse(200, SuccessJson);
            }
            if (path.EndsWith("/WIPInStationCheck"))
            {
                busy.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return JsonResponse(200, SuccessJson);
            }

            return JsonResponse(200, SuccessJson);
        });
        var config = NewConfig();
        config.TimeoutMs = 100;
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        try
        {
            var success = await api.HeartbeatAsync(new HeartbeatRequest { Is_Online = true });
            Check(failures, success.IsSuccess && success.HttpSucceeded,
                "HTTP 与 MES 业务成功未正确识别。");
            var businessFailure = await api.LoginCheckAsync(new LoginCheckRequest());
            Check(failures,
                businessFailure.HttpSucceeded && businessFailure.IsBusinessFailure &&
                !businessFailure.IsSuccess && businessFailure.ReturnCode == "E2106",
                "MES 业务校验失败未与 HTTP 成功区分。");
            var httpFailure = await api.RawMaterialFeedingCheckAsync(
                new RawMaterialFeedingCheckRequest());
            Check(failures, httpFailure.IsTransportFailure && !httpFailure.HttpSucceeded,
                "HTTP 非成功状态码未归类为通讯失败。");
            var timeout = await api.WIPFeedingCheckAsync(new WIPFeedingCheckRequest());
            Check(failures, timeout.IsTimeout,
                "超时未单独归类：状态=" + timeout.Status);
            config.TimeoutMs = 5000;
            using var cancellation = new CancellationTokenSource();
            var pending = api.WIPInStationCheckAsync(new WIPInStationCheckRequest(), cancellation.Token);
            await busy.Task.WaitAsync(TimeSpan.FromSeconds(2));
            cancellation.Cancel();
            var canceled = await pending;
            Check(failures, canceled.IsCanceled, "请求取消未单独归类：状态=" + canceled.Status);
        }
        finally
        {
            await service.StopAsync();
        }
    }

    private static async Task TestValidationFailureStopsDependentActionAsync(List<string> failures)
    {
        var logger = new MessageIntegrationSelfCheck.TestLogger();
        var handler = new MessageIntegrationSelfCheck.CapturingHandler((request, _, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/WIPInStationCheck"))
            {
                return Task.FromResult(JsonResponse(200,
                    """{"Return_Code":"F","Msg":"部分失败","Data":[{"WIP_NO":"W1","Return_Code":"E2302","Msg":"失败"}]}"""));
            }

            return Task.FromResult(JsonResponse(200,
                """{"Return_Code":"E2206","Msg":"上料点编码字段不能为空"}"""));
        });
        var config = NewConfig();
        await using var service = new MesService(logger, handler);
        await service.StartAsync(CancellationToken.None);
        var api = new MesApiService(service, () => config);
        try
        {
            var rawMaterial = await api.RawMaterialFeedingCheckAsync(new RawMaterialFeedingCheckRequest());
            var feedingActionExecuted = false;
            if (rawMaterial.IsSuccess)
                feedingActionExecuted = true;
            Check(failures, rawMaterial.IsBusinessFailure && !feedingActionExecuted,
                "原材料投料 MES 校验失败时仍继续执行了依赖动作。");

            var inStation = await api.WIPInStationCheckAsync(new WIPInStationCheckRequest());
            var inStationActionExecuted = false;
            if (inStation.IsSuccess)
                inStationActionExecuted = true;
            Check(failures,
                inStation.IsPartialSuccess && !inStation.IsSuccess && !inStationActionExecuted,
                "在制品进站部分失败时仍继续执行了依赖动作。");
        }
        finally
        {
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
        DebugMode = false,
        HeartbeatEnabled = true,
        HeartbeatIntervalMs = 10000,
        ProcessDataUploadEnabled = true,
        ProcessDataUploadIntervalMs = 5000
    };

    private static HttpResponseMessage JsonResponse(int statusCode, string body) => new((HttpStatusCode)statusCode)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private static async Task WaitUntilAsync(Func<bool> condition, string error, int timeoutMs = 2000)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition())
        {
            if (stopwatch.ElapsedMilliseconds > timeoutMs)
                throw new TimeoutException(error);
            await Task.Delay(10);
        }
    }

    private static void UpdateMax(ref int target, int value)
    {
        int current;
        while (value > (current = Volatile.Read(ref target)))
        {
            if (Interlocked.CompareExchange(ref target, value, current) == current)
                break;
        }
    }

    private static void Check(List<string> failures, bool condition, string message)
    {
        if (!condition)
            failures.Add(message);
    }
}
