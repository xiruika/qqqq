using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using Contracts;
using Plugins.MES.Configuration;
using Plugins.MES.Models;
using Plugins.MES.Services;

internal static class ConfigurationSelfCheck
{
    public static async Task RunAllAsync(List<string> failures)
    {
        await TestRoundTripAsync(failures);
        await TestBasedUrlWithApiSuffixAsync(failures);
        await TestCustomEndpointAsync(failures);
    }

    private static async Task TestRoundTripAsync(List<string> failures)
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "opencode-mes-config-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "mes.json");
        try
        {
            var original = new MesConfiguration
            {
                BaseUrl = "http://127.0.0.1:9000",
                EquipPcId = "PC-01",
                EquipPcPassword = "Secret!Pass123",
                EquipCode = "EQ-01",
                TimeoutMs = 2500,
                Enabled = false,
                HeartbeatEnabled = false,
                HeartbeatIntervalMs = 15000,
                ProcessDataUploadEnabled = false,
                ProcessDataUploadIntervalMs = 7000
            };
            original.Endpoints["Heartbeat"] = "/api/yyy/Heartbeat";
            original.Save(file);
            var loaded = MesConfiguration.Load(file);
            Check(failures,
                loaded.BaseUrl == original.BaseUrl &&
                loaded.EquipPcId == original.EquipPcId &&
                loaded.EquipPcPassword == original.EquipPcPassword &&
                loaded.EquipCode == original.EquipCode &&
                loaded.TimeoutMs == original.TimeoutMs &&
                loaded.Enabled == original.Enabled &&
                loaded.HeartbeatEnabled == original.HeartbeatEnabled &&
                loaded.HeartbeatIntervalMs == original.HeartbeatIntervalMs &&
                loaded.ProcessDataUploadEnabled == original.ProcessDataUploadEnabled &&
                loaded.ProcessDataUploadIntervalMs == original.ProcessDataUploadIntervalMs &&
                loaded.GetEndpointPath("Heartbeat") == "/api/yyy/Heartbeat" &&
                loaded.GetEndpointPath("AlarmUpload") == "/api/AlarmUpload",
                "MES 配置保存后重新读取字段不一致。");

            var legacyFile = Path.Combine(directory, "legacy.json");
            await File.WriteAllTextAsync(legacyFile,
                """{"Version":1,"BaseUrl":"http://127.0.0.1:9000","EquipPcId":"PC-01","EquipPcPassword":"Secret!Pass123","EquipCode":"EQ-01"}""");
            var legacy = MesConfiguration.Load(legacyFile);
            Check(failures, legacy.GetEndpointPath("Heartbeat") == "/api/Heartbeat",
                "旧配置缺少接口地址时未回退到默认地址：" + legacy.GetEndpointPath("Heartbeat"));

            var blankEndpoint = new MesConfiguration
            {
                BaseUrl = "http://127.0.0.1:9000",
                EquipPcId = "PC-01",
                EquipPcPassword = "Secret!Pass123",
                EquipCode = "EQ-01"
            };
            blankEndpoint.Endpoints["Heartbeat"] = " ";
            var blankRejected = false;
            try { blankEndpoint.Save(Path.Combine(directory, "blank.json")); }
            catch (InvalidDataException) { blankRejected = true; }
            Check(failures, blankRejected, "MES 接口地址为空时未被拒绝保存。");

            var missingCredentials = new MesConfiguration { BaseUrl = "http://127.0.0.1:9000" };
            var rejected = false;
            try { missingCredentials.Save(Path.Combine(directory, "missing.json")); }
            catch (InvalidDataException) { rejected = true; }
            Check(failures, rejected, "MES 配置缺少账号密码时未被拒绝保存。");
            Check(failures, !File.Exists(Path.Combine(directory, "missing.json")),
                "MES 配置校验失败后仍写出了配置文件。");
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch { }
        }
    }

    private static async Task TestBasedUrlWithApiSuffixAsync(List<string> failures)
    {
        HttpRequestMessage? captured = null;
        var handler = new CaptureHandler(request =>
        {
            captured = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"Return_Code":"S","Msg":"成功"}""", Encoding.UTF8, "application/json")
            });
        });
        await using var service = new MesService(new NoopLogger(), handler);
        await service.StartAsync(CancellationToken.None);
        var config = new MesConfiguration
        {
            BaseUrl = "http://127.0.0.1:9000/api/",
            EquipPcId = "PC-01",
            EquipPcPassword = "Secret!Pass123",
            EquipCode = "EQ-01"
        };
        try
        {
            var result = await service.PostJsonAsync<Plugins.MES.Models.Api.HeartbeatRequest, Plugins.MES.Models.Api.HeartbeatResponse>(
                "Heartbeat",
                new Plugins.MES.Models.Api.HeartbeatRequest { Is_Online = true },
                config,
                CancellationToken.None);
            Check(failures, result.Success, "BaseUrl 带 /api 后缀时请求失败。");
            Check(failures, captured?.RequestUri?.ToString() == "http://127.0.0.1:9000/api/Heartbeat",
                "BaseUrl 带 /api 后缀时生成了重复的接口地址：" + captured?.RequestUri);
        }
        finally
        {
            await service.StopAsync();
        }
    }

    private static async Task TestCustomEndpointAsync(List<string> failures)
    {
        HttpRequestMessage? captured = null;
        var handler = new CaptureHandler(request =>
        {
            captured = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"Return_Code":"S","Msg":"成功"}""", Encoding.UTF8, "application/json")
            });
        });
        await using var service = new MesService(new NoopLogger(), handler);
        await service.StartAsync(CancellationToken.None);
        var config = new MesConfiguration
        {
            BaseUrl = "http://127.0.0.1:9000/api/",
            EquipPcId = "PC-01",
            EquipPcPassword = "Secret!Pass123",
            EquipCode = "EQ-01"
        };
        config.Endpoints["Heartbeat"] = "/api/yyy/xxx";
        try
        {
            var result = await service.PostJsonAsync<Plugins.MES.Models.Api.HeartbeatRequest, Plugins.MES.Models.Api.HeartbeatResponse>(
                "Heartbeat",
                new Plugins.MES.Models.Api.HeartbeatRequest { Is_Online = true },
                config,
                CancellationToken.None);
            Check(failures, result.Success, "自定义接口地址时请求失败。");
            Check(failures, captured?.RequestUri?.ToString() == "http://127.0.0.1:9000/api/yyy/xxx",
                "自定义接口地址未生效：" + captured?.RequestUri);
        }
        finally
        {
            await service.StopAsync();
        }
    }

    private static void Check(List<string> failures, bool condition, string message)
    {
        if (!condition)
            failures.Add(message);
    }

    private sealed class CaptureHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request);
    }

    private sealed class NoopLogger : IPluginLogger
    {
        public void Debug(string message) { }
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }
}
