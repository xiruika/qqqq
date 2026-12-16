using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class ResultDataUploadAssemblyRequest : MesUploadRequestBase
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
    public List<ResultDataUploadAssemblyOutItem> Out_List { get; set; } = [];
}

public sealed class ResultDataUploadAssemblyOutItem
{
    [JsonPropertyName("Out_Lot_No")]
    public string Out_Lot_No { get; set; } = "";

    [JsonPropertyName("Out_Tray_No")]
    public string? Out_Tray_No { get; set; } = "";

    [JsonPropertyName("Batch_Code")]
    public List<string> Batch_Code { get; set; } = [];

    [JsonPropertyName("In_Lot_No")]
    public List<string> In_Lot_No { get; set; } = [];

    [JsonPropertyName("In_Tray_No")]
    public List<string> In_Tray_No { get; set; } = [];

    [JsonPropertyName("Is_NG")]
    public int? Is_NG { get; set; }

    [JsonPropertyName("NG_Code")]
    public List<string> NG_Code { get; set; } = [];

    [JsonPropertyName("Param_List")]
    public List<ResultDataUploadAssemblyParam> Param_List { get; set; } = [];
}

public sealed class ResultDataUploadAssemblyParam
{
    [JsonPropertyName("Param_Code")]
    public string Param_Code { get; set; } = "";

    [JsonPropertyName("Param_Value")]
    public string Param_Value { get; set; } = "";
}

public sealed class ResultDataUploadAssemblyResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
