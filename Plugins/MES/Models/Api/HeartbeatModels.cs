using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class HeartbeatRequest : MesUploadRequestBase
{
    [JsonPropertyName("Is_Online")]
    public bool? Is_Online { get; set; }
}

public sealed class HeartbeatResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
