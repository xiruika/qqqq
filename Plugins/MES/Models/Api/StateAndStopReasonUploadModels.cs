using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class StateAndStopReasonUploadRequest : MesUploadRequestBase
{
    [JsonPropertyName("Status")]
    public int? Status { get; set; }

    [JsonPropertyName("Start_Time")]
    public string Start_Time { get; set; } = "";

    [JsonPropertyName("Reason_Code")]
    public int? Reason_Code { get; set; }
}

public sealed class StateAndStopReasonUploadResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
