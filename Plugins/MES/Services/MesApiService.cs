using Plugins.MES.Configuration;
using Plugins.MES.Models;
using Plugins.MES.Models.Api;

namespace Plugins.MES.Services;

internal sealed class MesApiService
{
    private readonly MesService _http;
    private readonly Func<MesConfiguration> _configuration;

    public MesApiService(MesService http, Func<MesConfiguration> configuration)
    {
        _http = http;
        _configuration = configuration;
    }

    public Task<MesApiResult<HeartbeatResponse>> HeartbeatAsync(
        HeartbeatRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<HeartbeatRequest, HeartbeatResponse>(
            "Heartbeat", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<StateAndStopReasonUploadResponse>> StateAndStopReasonUploadAsync(
        StateAndStopReasonUploadRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<StateAndStopReasonUploadRequest, StateAndStopReasonUploadResponse>(
            "StateAndStopReasonUpload", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<AlarmUploadResponse>> AlarmUploadAsync(
        AlarmUploadRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<AlarmUploadRequest, AlarmUploadResponse>(
            "AlarmUpload", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<ProcessDataUploadResponse>> ProcessDataUploadAsync(
        ProcessDataUploadRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<ProcessDataUploadRequest, ProcessDataUploadResponse>(
            "ProcessDataUpload", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<ToolingUsageUploadResponse>> ToolingUsageUploadAsync(
        ToolingUsageUploadRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<ToolingUsageUploadRequest, ToolingUsageUploadResponse>(
            "ToolingUsageUpload", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<File_PathUploadResponse>> File_PathUploadAsync(
        File_PathUploadRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<File_PathUploadRequest, File_PathUploadResponse>(
            "File_PathUpload", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<LoginCheckResponse>> LoginCheckAsync(
        LoginCheckRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<LoginCheckRequest, LoginCheckResponse>(
            "LoginCheck", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<RawMaterialFeedingCheckResponse>> RawMaterialFeedingCheckAsync(
        RawMaterialFeedingCheckRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<RawMaterialFeedingCheckRequest, RawMaterialFeedingCheckResponse>(
            "RawMaterialFeedingCheck", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<WIPFeedingCheckResponse>> WIPFeedingCheckAsync(
        WIPFeedingCheckRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<WIPFeedingCheckRequest, WIPFeedingCheckResponse>(
            "WIPFeedingCheck", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<WIPInStationCheckResponse>> WIPInStationCheckAsync(
        WIPInStationCheckRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<WIPInStationCheckRequest, WIPInStationCheckResponse>(
            "WIPInStationCheck", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<TrayCodeFeedingCheckResponse>> TrayCodeFeedingCheckAsync(
        TrayCodeFeedingCheckRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<TrayCodeFeedingCheckRequest, TrayCodeFeedingCheckResponse>(
            "TrayCodeFeedingCheck", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<WIPRepeatabilitycheckResponse>> WIPRepeatabilitycheckAsync(
        WIPRepeatabilitycheckRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<WIPRepeatabilitycheckRequest, WIPRepeatabilitycheckResponse>(
            "WIPRepeatabilitycheck", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<MaterialUniqueCheckResponse>> MaterialUniqueCheckAsync(
        MaterialUniqueCheckRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<MaterialUniqueCheckRequest, MaterialUniqueCheckResponse>(
            "MaterialUniqueCheck", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<DataRequestOperationResponse>> DataRequestOperationAsync(
        DataRequestOperationRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<DataRequestOperationRequest, DataRequestOperationResponse>(
            "DataRequestOperation", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<RequestWipNoResponse>> RequestWipNoAsync(
        RequestWipNoRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<RequestWipNoRequest, RequestWipNoResponse>(
            "RequestWipNo", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<GenerateWipNoResponse>> GenerateWipNoAsync(
        GenerateWipNoRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<GenerateWipNoRequest, GenerateWipNoResponse>(
            "GenerateWipNo", request, r => (r.EffectiveCode, r.Msg), cancellationToken);

    public Task<MesApiResult<ResultDataUploadElectrodeResponse>> ResultDataUploadElectrodeAsync(
        ResultDataUploadElectrodeRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<ResultDataUploadElectrodeRequest, ResultDataUploadElectrodeResponse>(
            "ResultDataUploadElectrode", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<ResultDataUploadAssemblyResponse>> ResultDataUploadAssemblyAsync(
        ResultDataUploadAssemblyRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<ResultDataUploadAssemblyRequest, ResultDataUploadAssemblyResponse>(
            "ResultDataUploadAssembly", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<StepResultDataUploadAssemblyResponse>> StepResultDataUploadAssemblyAsync(
        StepResultDataUploadAssemblyRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<StepResultDataUploadAssemblyRequest, StepResultDataUploadAssemblyResponse>(
            "StepResultDataUploadAssembly", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<SortResultDataUploadAssemblyResponse>> SortResultDataUploadAssemblyAsync(
        SortResultDataUploadAssemblyRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<SortResultDataUploadAssemblyRequest, SortResultDataUploadAssemblyResponse>(
            "SortResultDataUploadAssembly", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<TraycodeCheckResponse>> TraycodeCheckAsync(
        TraycodeCheckRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<TraycodeCheckRequest, TraycodeCheckResponse>(
            "TraycodeCheck", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<BindingCellCheckResponse>> BindingCellCheckAsync(
        BindingCellCheckRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<BindingCellCheckRequest, BindingCellCheckResponse>(
            "BindingCellCheck", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<CellBindingResponse>> CellBindingAsync(
        CellBindingRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<CellBindingRequest, CellBindingResponse>(
            "CellBinding", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<TraycodeInStationResponse>> TraycodeInStationAsync(
        TraycodeInStationRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<TraycodeInStationRequest, TraycodeInStationResponse>(
            "TraycodeInStation", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<TraycodeOutStationResponse>> TraycodeOutStationAsync(
        TraycodeOutStationRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<TraycodeOutStationRequest, TraycodeOutStationResponse>(
            "TraycodeOutStation", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<NGCellOutResponse>> NGCellOutAsync(
        NGCellOutRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<NGCellOutRequest, NGCellOutResponse>(
            "NGCellOut", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<CellUnbindingResponse>> CellUnbindingAsync(
        CellUnbindingRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<CellUnbindingRequest, CellUnbindingResponse>(
            "CellUnbinding", request, r => (r.Return_Code, r.Msg), cancellationToken);

    public Task<MesApiResult<WorkOrdersInfoResponse>> WorkOrdersInfoRequestAsync(
        WorkOrdersInfoRequest request,
        CancellationToken cancellationToken = default) =>
        PostAsync<WorkOrdersInfoRequest, WorkOrdersInfoResponse>(
            "WorkOrdersInfoRequest", request, r => (r.Return_Code, r.Msg), cancellationToken);

    private async Task<MesApiResult<TResponse>> PostAsync<TRequest, TResponse>(
        string interfaceName,
        TRequest request,
        Func<TResponse, (string? Code, string? Message)> businessResult,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var configuration = _configuration();

        if (configuration.DebugMode && request is MesUploadRequestBase)
        {
            var errors = MesDebugValidator.ValidateUpload(request);
            if (errors.Count > 0)
            {
                var message = "调试模式字段校验失败：" + string.Join("；", errors);
                return new MesApiResult<TResponse>(
                    MesApiStatus.DebugValidationFailed,
                    null,
                    null,
                    message,
                    default,
                    message,
                    errors,
                    0);
            }
        }

        MesHttpResult<TResponse> httpResult;
        try
        {
            httpResult = await _http.PostJsonAsync<TRequest, TResponse>(
                interfaceName,
                request,
                configuration,
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new MesApiResult<TResponse>(
                MesApiStatus.Canceled,
                null,
                null,
                null,
                default,
                "请求已取消。",
                [],
                0);
        }

        if (!httpResult.Success)
        {
            return new MesApiResult<TResponse>(
                httpResult.FailureKind == MesHttpFailureKind.Timeout
                    ? MesApiStatus.Timeout
                    : MesApiStatus.TransportFailure,
                httpResult.StatusCode,
                null,
                null,
                httpResult.Data,
                httpResult.ErrorMessage,
                [],
                httpResult.ElapsedMilliseconds);
        }

        if (httpResult.Data is null)
        {
            const string error = "MES 响应正文为空或无法解析为响应模型。";
            return new MesApiResult<TResponse>(
                MesApiStatus.TransportFailure,
                httpResult.StatusCode,
                null,
                null,
                httpResult.Data,
                error,
                [],
                httpResult.ElapsedMilliseconds);
        }

        var (code, messageValue) = businessResult(httpResult.Data);
        var normalizedCode = code?.Trim();
        var status = normalizedCode?.ToUpperInvariant() switch
        {
            "S" => MesApiStatus.Success,
            "F" => MesApiStatus.PartialSuccess,
            _ => MesApiStatus.BusinessFailure
        };
        return new MesApiResult<TResponse>(
            status,
            httpResult.StatusCode,
            normalizedCode,
            messageValue,
            httpResult.Data,
            null,
            [],
            httpResult.ElapsedMilliseconds);
    }
}
