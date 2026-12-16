using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class NGCellOutRequest : MesUploadRequestBase
{
    [JsonPropertyName("Tray_Code")]
    public string Tray_Code { get; set; } = "";

    [JsonPropertyName("Cell_Codes")]
    public List<NGCellOutCell> Cell_Codes { get; set; } = [];
}

public sealed class NGCellOutCell
{
    [JsonPropertyName("Cell_Code")]
    public string Cell_Code { get; set; } = "";

    [JsonPropertyName("NG_Code")]
    public string NG_Code { get; set; } = "";

    [JsonPropertyName("Location")]
    public string Location { get; set; } = "";

    [JsonPropertyName("NG_Source_Equip")]
    public string NG_Source_Equip { get; set; } = "";
}

public sealed class NGCellOutResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
