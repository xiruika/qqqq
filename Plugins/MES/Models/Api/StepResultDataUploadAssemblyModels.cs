using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class StepResultDataUploadAssemblyRequest : MesUploadRequestBase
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
    public List<StepResultDataUploadAssemblyOutItem> Out_List { get; set; } = [];
}

public sealed class StepResultDataUploadAssemblyOutItem
{
    [JsonPropertyName("Out_Lot_No")]
    public string Out_Lot_No { get; set; } = "";

    [JsonPropertyName("Out_Tray_No")]
    public string? Out_Tray_No { get; set; } = "";

    [JsonPropertyName("Batch_Code")]
    public List<string> Batch_Code { get; set; } = [];

    [JsonPropertyName("Is_NG")]
    public int? Is_NG { get; set; }

    [JsonPropertyName("NG_Code")]
    public List<string> NG_Code { get; set; } = [];

    [JsonPropertyName("Remark")]
    public string? Remark { get; set; } = "";

    [JsonPropertyName("Param_List")]
    public List<StepResultDataUploadAssemblyParam> Param_List { get; set; } = [];

    [JsonPropertyName("Step_List")]
    public List<StepResultDataUploadAssemblyStep> Step_List { get; set; } = [];
}

public sealed class StepResultDataUploadAssemblyParam
{
    [JsonPropertyName("Param_Code")]
    public string Param_Code { get; set; } = "";

    [JsonPropertyName("Param_Value")]
    public string Param_Value { get; set; } = "";
}

public sealed class StepResultDataUploadAssemblyStep
{
    [JsonPropertyName("Step_No")]
    public string Step_No { get; set; } = "";

    [JsonPropertyName("Step_Param_List")]
    public List<StepResultDataUploadAssemblyStepParam> Step_Param_List { get; set; } = [];
}

public sealed class StepResultDataUploadAssemblyStepParam
{
    [JsonPropertyName("Step_Param_Code")]
    public string Step_Param_Code { get; set; } = "";

    [JsonPropertyName("Step_Param_Value")]
    public string Step_Param_Value { get; set; } = "";
}

public sealed class StepResultDataUploadAssemblyResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
