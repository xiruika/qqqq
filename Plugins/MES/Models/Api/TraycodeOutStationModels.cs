using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class TraycodeOutStationRequest : MesUploadRequestBase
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

    [JsonPropertyName("Tray_Code")]
    public string Tray_Code { get; set; } = "";

    [JsonPropertyName("Is_NG")]
    public int? Is_NG { get; set; }

    [JsonPropertyName("NG_Code")]
    public List<string> NG_Code { get; set; } = [];

    [JsonPropertyName("Param_List")]
    public List<TraycodeOutStationParam> Param_List { get; set; } = [];

    [JsonPropertyName("Step_List")]
    public List<TraycodeOutStationStep> Step_List { get; set; } = [];
}

public sealed class TraycodeOutStationParam
{
    [JsonPropertyName("Param_Code")]
    public string Param_Code { get; set; } = "";

    [JsonPropertyName("Param_Value")]
    public string Param_Value { get; set; } = "";
}

public sealed class TraycodeOutStationStep
{
    // 字段表为 Step；同页示例混用了 Step_No 和 StepParamList。
    [JsonPropertyName("Step")]
    public string Step { get; set; } = "";

    [JsonPropertyName("Step_Param_List")]
    public List<TraycodeOutStationStepParam> Step_Param_List { get; set; } = [];
}

public sealed class TraycodeOutStationStepParam
{
    [JsonPropertyName("Step_Param_Code")]
    public string Step_Param_Code { get; set; } = "";

    [JsonPropertyName("Step_Param_Value")]
    public string Step_Param_Value { get; set; } = "";
}

public sealed class TraycodeOutStationResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
