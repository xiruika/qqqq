using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class TrayCodeFeedingCheckRequest
{
    [JsonPropertyName("EquipPC_ID")]
    public string EquipPC_ID { get; set; } = "";

    [JsonPropertyName("EquipPC_Password")]
    public string EquipPC_Password { get; set; } = "";

    [JsonPropertyName("Feeding_Code")]
    public string Feeding_Code { get; set; } = "";

    [JsonPropertyName("Check_Time")]
    public string Check_Time { get; set; } = "";

    [JsonPropertyName("Tray_Code")]
    public string Tray_Code { get; set; } = "";
}

public sealed class TrayCodeFeedingCheckResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
