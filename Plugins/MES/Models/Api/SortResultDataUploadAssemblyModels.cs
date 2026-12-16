using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class SortResultDataUploadAssemblyRequest : MesUploadRequestBase
{
    [JsonPropertyName("Start_Time")]
    public string Start_Time { get; set; } = "";

    [JsonPropertyName("End_Time")]
    public string End_Time { get; set; } = "";

    [JsonPropertyName("Manufacture_Code")]
    public string? Manufacture_Code { get; set; } = "";

    [JsonPropertyName("Remark")]
    public string? Remark { get; set; } = "";

    [JsonPropertyName("Operator")]
    public string? Operator { get; set; } = "";

    [JsonPropertyName("Out_List")]
    public List<SortResultDataUploadAssemblyOutItem> Out_List { get; set; } = [];
}

public sealed class SortResultDataUploadAssemblyOutItem
{
    [JsonPropertyName("Out_Lot_No")]
    public string Out_Lot_No { get; set; } = "";

    [JsonPropertyName("Out_Tray_No")]
    public string? Out_Tray_No { get; set; } = "";

    [JsonPropertyName("Gear")]
    public string? Gear { get; set; } = "";

    [JsonPropertyName("Is_NG")]
    public int? Is_NG { get; set; }

    [JsonPropertyName("NG_Code")]
    public List<string> NG_Code { get; set; } = [];

    [JsonPropertyName("Remark")]
    public string? Remark { get; set; } = "";

    [JsonPropertyName("Param_List")]
    public List<SortResultDataUploadAssemblyParam> Param_List { get; set; } = [];
}

public sealed class SortResultDataUploadAssemblyParam
{
    [JsonPropertyName("Param_Code")]
    public string Param_Code { get; set; } = "";

    [JsonPropertyName("Param_Value")]
    public string Param_Value { get; set; } = "";
}

public sealed class SortResultDataUploadAssemblyResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
