using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class ToolingUsageUploadRequest : MesUploadRequestBase
{
    [JsonPropertyName("Start_Time")]
    public string Start_Time { get; set; } = "";

    [JsonPropertyName("Tooling_List")]
    public List<ToolingUsageItem> Tooling_List { get; set; } = [];
}

public sealed class ToolingUsageItem
{
    [JsonPropertyName("Tooling_Location")]
    public string Tooling_Location { get; set; } = "";

    [JsonPropertyName("Usage")]
    public decimal? Usage { get; set; }
}

public sealed class ToolingUsageUploadResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
