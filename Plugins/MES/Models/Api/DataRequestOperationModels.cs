using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class DataRequestOperationRequest
{
    [JsonPropertyName("EquipPC_ID")]
    public string EquipPC_ID { get; set; } = "";

    [JsonPropertyName("EquipPC_Password")]
    public string EquipPC_Password { get; set; } = "";

    [JsonPropertyName("Equip_Code")]
    public string Equip_Code { get; set; } = "";

    [JsonPropertyName("Request_Time")]
    public string Request_Time { get; set; } = "";

    [JsonPropertyName("Wip_No")]
    public string Wip_No { get; set; } = "";

    // 字段表为 Param_List；Excel 请求示例为 PARAM_LIST。
    [JsonPropertyName("Param_List")]
    public List<DataRequestOperationParam> Param_List { get; set; } = [];
}

public sealed class DataRequestOperationParam
{
    [JsonPropertyName("OP_Code")]
    public string OP_Code { get; set; } = "";

    [JsonPropertyName("Param_Codes")]
    public List<string> Param_Codes { get; set; } = [];
}

public sealed class DataRequestOperationResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }

    [JsonPropertyName("Data")]
    public List<DataRequestOperationDataItem>? Data { get; set; }
}

public sealed class DataRequestOperationDataItem
{
    [JsonPropertyName("OP_CODE")]
    public string? OP_CODE { get; set; }

    [JsonPropertyName("PARAM_LIST")]
    public List<DataRequestOperationParamResult> PARAM_LIST { get; set; } = [];
}

public sealed class DataRequestOperationParamResult
{
    [JsonPropertyName("PARAM_CODE")]
    public string? PARAM_CODE { get; set; }

    [JsonPropertyName("PARAM_VALUE")]
    public string? PARAM_VALUE { get; set; }
}
