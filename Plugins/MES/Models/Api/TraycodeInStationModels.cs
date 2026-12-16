using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class TraycodeInStationRequest : MesUploadRequestBase
{
    [JsonPropertyName("Tray_Code")]
    public string Tray_Code { get; set; } = "";

    [JsonPropertyName("Tray_In_Type")]
    public string? Tray_In_Type { get; set; } = "";

    [JsonPropertyName("Station")]
    public string? Station { get; set; } = "";

    [JsonPropertyName("Tray_In_Time")]
    public string? Tray_In_Time { get; set; } = "";

    [JsonPropertyName("Operator")]
    public string? Operator { get; set; } = "";
}

public sealed class TraycodeInStationResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
