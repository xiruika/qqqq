using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class WIPInStationCheckRequest
{
    [JsonPropertyName("EquipPC_ID")]
    public string EquipPC_ID { get; set; } = "";

    [JsonPropertyName("EquipPC_Password")]
    public string EquipPC_Password { get; set; } = "";

    [JsonPropertyName("Equip_Code")]
    public string Equip_Code { get; set; } = "";

    [JsonPropertyName("Check_Time")]
    public string Check_Time { get; set; } = "";

    [JsonPropertyName("Wip_List")]
    public List<WIPInStationCheckWip> Wip_List { get; set; } = [];

    [JsonPropertyName("Operator")]
    public string? Operator { get; set; } = "";
}

public sealed class WIPInStationCheckWip
{
    [JsonPropertyName("WIP_NO")]
    public string WIP_NO { get; set; } = "";
}

public sealed class WIPInStationCheckResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }

    [JsonPropertyName("Data")]
    public List<WIPInStationCheckDataItem>? Data { get; set; }
}

public sealed class WIPInStationCheckDataItem
{
    // Excel 字段表为 Wip_No，示例为 WIP_NO，两个名称都保留以兼容。
    [JsonPropertyName("Wip_No")]
    public string? Wip_No { get; set; }

    [JsonPropertyName("WIP_NO")]
    public string? WIP_NO { get; set; }

    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }

    [JsonIgnore]
    public string? EffectiveWipNo => !string.IsNullOrEmpty(Wip_No) ? Wip_No : WIP_NO;
}
