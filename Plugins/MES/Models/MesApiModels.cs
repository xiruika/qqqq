namespace Plugins.MES.Models;

public enum MesApiStatus
{
    Success,
    PartialSuccess,
    BusinessFailure,
    DebugValidationFailed,
    TransportFailure,
    Timeout,
    Canceled
}

public sealed record MesApiResult<TResponse>(
    MesApiStatus Status,
    int? StatusCode,
    string? ReturnCode,
    string? Message,
    TResponse? Response,
    string? ErrorMessage,
    IReadOnlyList<string> ValidationErrors,
    long ElapsedMilliseconds)
{
    public bool IsSuccess => Status == MesApiStatus.Success;
    public bool IsPartialSuccess => Status == MesApiStatus.PartialSuccess;
    public bool IsBusinessFailure => Status == MesApiStatus.BusinessFailure;
    public bool IsDebugValidationFailure => Status == MesApiStatus.DebugValidationFailed;
    public bool IsTransportFailure => Status == MesApiStatus.TransportFailure;
    public bool IsTimeout => Status == MesApiStatus.Timeout;
    public bool IsCanceled => Status == MesApiStatus.Canceled;
    public bool HttpSucceeded => StatusCode is >= 200 and < 300 &&
        Status is not (MesApiStatus.TransportFailure or MesApiStatus.Timeout or MesApiStatus.Canceled);
}
