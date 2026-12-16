using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class ResultDataUploadElectrodeRequest : MesUploadRequestBase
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
    public List<ResultDataUploadElectrodeOutItem> Out_List { get; set; } = [];
}

public sealed class ResultDataUploadElectrodeOutItem
{
    [JsonPropertyName("Out_Lot_No")]
    public string Out_Lot_No { get; set; } = "";

    [JsonPropertyName("Finish_Qty")]
    public string Finish_Qty { get; set; } = "";

    [JsonPropertyName("Out_Tray_No")]
    public string? Out_Tray_No { get; set; } = "";

    [JsonPropertyName("Batch_Code")]
    public List<string> Batch_Code { get; set; } = [];

    [JsonPropertyName("In_Lot_No")]
    public List<string> In_Lot_No { get; set; } = [];

    [JsonPropertyName("In_Tray_No")]
    public List<string> In_Tray_No { get; set; } = [];

    [JsonPropertyName("NG_Detail")]
    public List<ResultDataUploadElectrodeNgDetail> NG_Detail { get; set; } = [];

    [JsonPropertyName("Param_List")]
    public List<ResultDataUploadElectrodeParam> Param_List { get; set; } = [];
}

public sealed class ResultDataUploadElectrodeNgDetail
{
    [JsonPropertyName("NG_Code")]
    public string? NG_Code { get; set; } = "";

    [JsonPropertyName("NG_Qty")]
    public string? NG_Qty { get; set; } = "";
}

public sealed class ResultDataUploadElectrodeParam
{
    [JsonPropertyName("Param_Code")]
    public string Param_Code { get; set; } = "";

    [JsonPropertyName("Param_Value")]
    public string Param_Value { get; set; } = "";
}

public sealed class ResultDataUploadElectrodeResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
