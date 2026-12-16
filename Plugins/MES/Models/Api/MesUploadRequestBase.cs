using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

/// <summary>上传类接口共用的报文头字段，字段名严格对应 Excel。</summary>
public abstract class MesUploadRequestBase
{
    [JsonPropertyName("EquipPC_ID")]
    public string EquipPC_ID { get; set; } = "";

    [JsonPropertyName("EquipPC_Password")]
    public string EquipPC_Password { get; set; } = "";

    [JsonPropertyName("Equip_Code")]
    public string Equip_Code { get; set; } = "";

    /// <summary>上传时间，格式 YYYY/MM/DD HH24:MI:SS 或时间戳。</summary>
    [JsonPropertyName("Upload_Time")]
    public string Upload_Time { get; set; } = "";
}
