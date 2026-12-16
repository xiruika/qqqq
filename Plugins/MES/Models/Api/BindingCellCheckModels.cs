using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class BindingCellCheckRequest : MesUploadRequestBase
{
    [JsonPropertyName("Cell_Code")]
    public string Cell_Code { get; set; } = "";
}

public sealed class BindingCellCheckResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
