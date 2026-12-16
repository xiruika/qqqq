namespace Plugins.MES.Models;

public enum MesHttpFailureKind
{
    None,
    Timeout,
    Transport,
    HttpError,
    InvalidResponse
}

public sealed record MesHttpResult<TResponse>(
    bool Success,
    int? StatusCode,
    TResponse? Data,
    string? RawBody,
    string? ErrorMessage,
    long ElapsedMilliseconds)
{
    public MesHttpFailureKind FailureKind { get; init; }
}
