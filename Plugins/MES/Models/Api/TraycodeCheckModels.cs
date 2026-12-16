using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class TraycodeCheckRequest : MesUploadRequestBase
{
    [JsonPropertyName("Tray_Code")]
    public string Tray_Code { get; set; } = "";
}

public sealed class TraycodeCheckResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
