using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class RawMaterialFeedingCheckRequest
{
    [JsonPropertyName("EquipPC_ID")]
    public string EquipPC_ID { get; set; } = "";

    [JsonPropertyName("EquipPC_Password")]
    public string EquipPC_Password { get; set; } = "";

    [JsonPropertyName("Feeding_Code")]
    public string Feeding_Code { get; set; } = "";

    [JsonPropertyName("Check_Time")]
    public string Check_Time { get; set; } = "";

    [JsonPropertyName("Manufacture_Code")]
    public string? Manufacture_Code { get; set; } = "";

    [JsonPropertyName("Lot_No")]
    public string Lot_No { get; set; } = "";

    [JsonPropertyName("Qty")]
    public decimal? Qty { get; set; }

    [JsonPropertyName("Operator")]
    public string? Operator { get; set; } = "";
}

public sealed class RawMaterialFeedingCheckResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
