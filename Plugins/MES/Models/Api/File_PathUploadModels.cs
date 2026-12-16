using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class File_PathUploadRequest : MesUploadRequestBase
{
    [JsonPropertyName("Product_List")]
    public List<File_PathUploadProduct> Product_List { get; set; } = [];
}

public sealed class File_PathUploadProduct
{
    [JsonPropertyName("Wip_Code")]
    public string Wip_Code { get; set; } = "";

    [JsonPropertyName("Passed")]
    public int? Passed { get; set; }

    [JsonPropertyName("File_Path")]
    public string File_Path { get; set; } = "";

    [JsonPropertyName("File_Name")]
    public string File_Name { get; set; } = "";

    [JsonPropertyName("Collect_Time")]
    public string Collect_Time { get; set; } = "";
}

public sealed class File_PathUploadResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }
}
