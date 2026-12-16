using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class ProcessDataUploadRequest : MesUploadRequestBase
{
    [JsonPropertyName("Param_List")]
    public List<ProcessDataUploadParam> Param_List { get; set; } = [];
}

public sealed class ProcessDataUploadParam
{
    [JsonPropertyName("Param_Code")]
    public string Param_Code { get; set; } = "";

    [JsonPropertyName("Param_Value")]
    public string Param_Value { get; set; } = "";
}

public sealed class ProcessDataUploadResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
