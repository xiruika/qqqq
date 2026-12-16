using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class CellBindingRequest : MesUploadRequestBase
{
    [JsonPropertyName("Tray_Code")]
    public string Tray_Code { get; set; } = "";

    [JsonPropertyName("Operation")]
    public string? Operation { get; set; } = "";

    [JsonPropertyName("Binding_Type")]
    public int? Binding_Type { get; set; }

    // Excel 字段表拼写为 Rewok_Process，同页示例拼写为 Rework_Process。
    [JsonPropertyName("Rewok_Process")]
    public string? Rewok_Process { get; set; } = "";

    [JsonPropertyName("Binding_Detail")]
    public List<CellBindingDetail> Binding_Detail { get; set; } = [];
}

public sealed class CellBindingDetail
{
    [JsonPropertyName("Cell_Code")]
    public string Cell_Code { get; set; } = "";

    [JsonPropertyName("Location")]
    public string Location { get; set; } = "";
}

public sealed class CellBindingResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
