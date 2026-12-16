using System.Net;
using System.Net.Http;
using System.Text;
using Contracts;
using Plugins.MES.Configuration;
using Plugins.MES.Models;
using Plugins.MES.Models.Api;
using Plugins.MES.Services;

internal static class EndpointFailureSelfCheck
{
    private const string BaseUrl = "http://127.0.0.1:9000/";

    private static readonly (string Name, Func<MesApiService, CancellationToken, Task<ResultView>> Invoke)[] Endpoints =
    [
        ("Heartbeat", (api, ct) => ViewAsync(api.HeartbeatAsync(new HeartbeatRequest(), ct))),
        ("StateAndStopReasonUpload", (api, ct) => ViewAsync(api.StateAndStopReasonUploadAsync(new StateAndStopReasonUploadRequest(), ct))),
        ("AlarmUpload", (api, ct) => ViewAsync(api.AlarmUploadAsync(new AlarmUploadRequest(), ct))),
        ("ProcessDataUpload", (api, ct) => ViewAsync(api.ProcessDataUploadAsync(new ProcessDataUploadRequest(), ct))),
        ("ToolingUsageUpload", (api, ct) => ViewAsync(api.ToolingUsageUploadAsync(new ToolingUsageUploadRequest(), ct))),
        ("File_PathUpload", (api, ct) => ViewAsync(api.File_PathUploadAsync(new File_PathUploadRequest(), ct))),
        ("LoginCheck", (api, ct) => ViewAsync(api.LoginCheckAsync(new LoginCheckRequest(), ct))),
        ("RawMaterialFeedingCheck", (api, ct) => ViewAsync(api.RawMaterialFeedingCheckAsync(new RawMaterialFeedingCheckRequest(), ct))),
        ("WIPFeedingCheck", (api, ct) => ViewAsync(api.WIPFeedingCheckAsync(new WIPFeedingCheckRequest(), ct))),
        ("WIPInStationCheck", (api, ct) => ViewAsync(api.WIPInStationCheckAsync(new WIPInStationCheckRequest(), ct))),
        ("TrayCodeFeedingCheck", (api, ct) => ViewAsync(api.TrayCodeFeedingCheckAsync(new TrayCodeFeedingCheckRequest(), ct))),
        ("WIPRepeatabilitycheck", (api, ct) => ViewAsync(api.WIPRepeatabilitycheckAsync(new WIPRepeatabilitycheckRequest(), ct))),
        ("MaterialUniqueCheck", (api, ct) => ViewAsync(api.MaterialUniqueCheckAsync(new MaterialUniqueCheckRequest(), ct))),
        ("DataRequestOperation", (api, ct) => ViewAsync(api.DataRequestOperationAsync(new DataRequestOperationRequest(), ct))),
        ("RequestWipNo", (api, ct) => ViewAsync(api.RequestWipNoAsync(new RequestWipNoRequest(), ct))),
        ("GenerateWipNo", (api, ct) => ViewAsync(api.GenerateWipNoAsync(new GenerateWipNoRequest(), ct))),
        ("ResultDataUploadElectrode", (api, ct) => ViewAsync(api.ResultDataUploadElectrodeAsync(new ResultDataUploadElectrodeRequest(), ct))),
        ("ResultDataUploadAssembly", (api, ct) => ViewAsync(api.ResultDataUploadAssemblyAsync(new ResultDataUploadAssemblyRequest(), ct))),
        ("StepResultDataUploadAssembly", (api, ct) => ViewAsync(api.StepResultDataUploadAssemblyAsync(new StepResultDataUploadAssemblyRequest(), ct))),
        ("SortResultDataUploadAssembly", (api, ct) => ViewAsync(api.SortResultDataUploadAssemblyAsync(new SortResultDataUploadAssemblyRequest(), ct))),
        ("TraycodeCheck", (api, ct) => ViewAsync(api.TraycodeCheckAsync(new TraycodeCheckRequest(), ct))),
        ("BindingCellCheck", (api, ct) => ViewAsync(api.BindingCellCheckAsync(new BindingCellCheckRequest(), ct))),
        ("CellBinding", (api, ct) => ViewAsync(api.CellBindingAsync(new CellBindingRequest(), ct))),
        ("TraycodeInStation", (api, ct) => ViewAsync(api.TraycodeInStationAsync(new TraycodeInStationRequest(), ct))),
        ("TraycodeOutStation", (api, ct) => ViewAsync(api.TraycodeOutStationAsync(new TraycodeOutStationRequest(), ct))),
        ("NGCellOut", (api, ct) => ViewAsync(api.NGCellOutAsync(new NGCellOutRequest(), ct))),
        ("CellUnbinding", (api, ct) => ViewAsync(api.CellUnbindingAsync(new CellUnbindingRequest(), ct))),
        ("WorkOrdersInfoRequest", (api, ct) => ViewAsync(api.WorkOrdersInfoRequestAsync(new WorkOrdersInfoRequest(), ct)))
    ];

    public static async Task RunAllAsync(List<string> failures)
    {
        if (Endpoints.Length != 28)
            failures.Add($"接口失败场景测试数量不是 28：{Endpoints.Length}");

        var handler = new ModeHandler();
        var config = new MesConfiguration
        {
            BaseUrl = BaseUrl,
            EquipPcId = "PC-01",
            EquipPcPassword = "Secret!Pass123",
            EquipCode = "EQ-01",
            TimeoutMs = 1000,
            DebugMode = false
        };
        await using var http = new MesService(new NoopLogger(), handler);
        await http.StartAsync(CancellationToken.None);
        var api = new MesApiService(http, () => config);

        try
        {
            foreach (var (name, invoke) in Endpoints)
            {
                handler.Mode = HandlerMode.NetworkException;
                var network = await invoke(api, CancellationToken.None);
                Check(failures,
                    network.Status == MesApiStatus.TransportFailure && !network.IsSuccess && network.StatusCode is null,
                    $"{name} 网络异常归类错误：{network.Status}，HTTP={network.StatusCode}。");

                handler.Mode = HandlerMode.HttpError;
                var httpError = await invoke(api, CancellationToken.None);
                Check(failures,
                    httpError.Status == MesApiStatus.TransportFailure &&
                    httpError.StatusCode == 500 && !httpError.HttpSucceeded && !httpError.IsSuccess,
                    $"{name} HTTP 500 归类错误：{httpError.Status}，HTTP={httpError.StatusCode}。");

                handler.Mode = HandlerMode.InvalidResponse;
                var invalid = await invoke(api, CancellationToken.None);
                Check(failures,
                    invalid.Status == MesApiStatus.TransportFailure &&
                    invalid.StatusCode == 200 && !invalid.HttpSucceeded && !invalid.IsSuccess,
                    $"{name} 非法响应 JSON 归类错误：{invalid.Status}，HTTP={invalid.StatusCode}。");

                handler.Mode = HandlerMode.BusinessFailure;
                var business = await invoke(api, CancellationToken.None);
                Check(failures,
                    business.Status == MesApiStatus.BusinessFailure &&
                    business.HttpSucceeded && !business.IsSuccess &&
                    business.ReturnCode == "E9999" && business.Message == "mock business failure",
                    $"{name} MES 业务失败解析错误：{business.Status}，" +
                    $"HTTP成功={business.HttpSucceeded}，返回码={business.ReturnCode}，消息={business.Message}。");
            }
        }
        finally
        {
            await http.StopAsync();
        }
    }

    private static async Task<ResultView> ViewAsync<TResponse>(Task<MesApiResult<TResponse>> task)
    {
        var result = await task.ConfigureAwait(false);
        return new ResultView(
            result.Status,
            result.StatusCode,
            result.ReturnCode,
            result.Message,
            result.IsSuccess,
            result.HttpSucceeded);
    }

    private static void Check(List<string> failures, bool condition, string message)
    {
        if (!condition)
            failures.Add(message);
    }

    private enum HandlerMode
    {
        NetworkException,
        HttpError,
        InvalidResponse,
        BusinessFailure
    }

    private sealed record ResultView(
        MesApiStatus Status,
        int? StatusCode,
        string? ReturnCode,
        string? Message,
        bool IsSuccess,
        bool HttpSucceeded);

    private sealed class ModeHandler : HttpMessageHandler
    {
        public HandlerMode Mode { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return Mode switch
            {
                HandlerMode.NetworkException => throw new HttpRequestException("connection refused"),
                HandlerMode.HttpError => Task.FromResult(Response(500, """{"Return_Code":"E0000","Msg":"http error"}""")),
                HandlerMode.InvalidResponse => Task.FromResult(Response(200, "not-json")),
                _ => Task.FromResult(Response(200, """{"Return_Code":"E9999","Msg":"mock business failure"}"""))
            };
        }

        private static HttpResponseMessage Response(int statusCode, string body) => new((HttpStatusCode)statusCode)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
    }

    private sealed class NoopLogger : IPluginLogger
    {
        public void Debug(string message) { }
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }
}
