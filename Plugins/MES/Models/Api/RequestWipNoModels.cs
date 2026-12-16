using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class RequestWipNoRequest
{
    [JsonPropertyName("EquipPC_ID")]
    public string EquipPC_ID { get; set; } = "";

    [JsonPropertyName("EquipPC_Password")]
    public string EquipPC_Password { get; set; } = "";

    [JsonPropertyName("Equip_Code")]
    public string Equip_Code { get; set; } = "";

    [JsonPropertyName("Request_Time")]
    public string Request_Time { get; set; } = "";
}

public sealed class RequestWipNoResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }

    [JsonPropertyName("WIPNO")]
    public List<string>? WIPNO { get; set; }
}
