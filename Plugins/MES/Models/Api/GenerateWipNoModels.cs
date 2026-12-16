using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class GenerateWipNoRequest
{
    [JsonPropertyName("EquipPC_ID")]
    public string EquipPC_ID { get; set; } = "";

    [JsonPropertyName("EquipPC_Password")]
    public string EquipPC_Password { get; set; } = "";

    [JsonPropertyName("Equip_Code")]
    public string Equip_Code { get; set; } = "";

    [JsonPropertyName("Request_Time")]
    public string Request_Time { get; set; } = "";

    [JsonPropertyName("Manufacture_Code")]
    public string? Manufacture_Code { get; set; } = "";

    [JsonPropertyName("Feeding_WIP")]
    public string? Feeding_WIP { get; set; } = "";

    [JsonPropertyName("Generate_Qty")]
    public decimal? Generate_Qty { get; set; }

    [JsonPropertyName("Operator")]
    public string? Operator { get; set; } = "";
}

public sealed class GenerateWipNoResponse
{
    // Excel 字段表为 Code，同一页响应示例为 Return_Code，两者都保留。
    [JsonPropertyName("Code")]
    public string? Code { get; set; }

    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }

    [JsonPropertyName("WIPNO")]
    public List<string>? WIPNO { get; set; }

    [JsonIgnore]
    public string? EffectiveCode => !string.IsNullOrWhiteSpace(Code) ? Code : Return_Code;
}
