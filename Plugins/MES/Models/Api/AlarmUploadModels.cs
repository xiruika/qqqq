using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class AlarmUploadRequest : MesUploadRequestBase
{
    [JsonPropertyName("Alarm_List")]
    public List<AlarmUploadItem> Alarm_List { get; set; } = [];
}

public sealed class AlarmUploadItem
{
    [JsonPropertyName("Alarm_Value")]
    public int? Alarm_Value { get; set; }

    [JsonPropertyName("Alarm_Code")]
    public string Alarm_Code { get; set; } = "";

    [JsonPropertyName("Start_Time")]
    public string Start_Time { get; set; } = "";
}

public sealed class AlarmUploadResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
