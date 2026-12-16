using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class WIPFeedingCheckRequest
{
    [JsonPropertyName("EquipPC_ID")]
    public string EquipPC_ID { get; set; } = "";

    [JsonPropertyName("EquipPC_Password")]
    public string EquipPC_Password { get; set; } = "";

    [JsonPropertyName("Manufacture_Code")]
    public string? Manufacture_Code { get; set; } = "";

    [JsonPropertyName("Feeding_Code")]
    public string Feeding_Code { get; set; } = "";

    [JsonPropertyName("Check_Time")]
    public string Check_Time { get; set; } = "";

    [JsonPropertyName("Wip_No")]
    public string Wip_No { get; set; } = "";

    [JsonPropertyName("Qty")]
    public decimal? Qty { get; set; }

    [JsonPropertyName("Operator")]
    public string? Operator { get; set; } = "";
}

public sealed class WIPFeedingCheckResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
