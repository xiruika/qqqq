using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class WIPRepeatabilitycheckRequest
{
    [JsonPropertyName("EquipPC_ID")]
    public string EquipPC_ID { get; set; } = "";

    [JsonPropertyName("EquipPC_Password")]
    public string EquipPC_Password { get; set; } = "";

    [JsonPropertyName("Equip_Code")]
    public string Equip_Code { get; set; } = "";

    [JsonPropertyName("Check_Time")]
    public string Check_Time { get; set; } = "";

    [JsonPropertyName("Wip_No")]
    public string Wip_No { get; set; } = "";
}

public sealed class WIPRepeatabilitycheckResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
