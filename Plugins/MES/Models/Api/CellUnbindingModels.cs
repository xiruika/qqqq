using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class CellUnbindingRequest : MesUploadRequestBase
{
    [JsonPropertyName("Tray_Code")]
    public string Tray_Code { get; set; } = "";
}

public sealed class CellUnbindingResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
