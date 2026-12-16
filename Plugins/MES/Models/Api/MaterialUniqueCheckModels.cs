using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class MaterialUniqueCheckRequest
{
    [JsonPropertyName("EquipPC_ID")]
    public string EquipPC_ID { get; set; } = "";

    [JsonPropertyName("EquipPC_Password")]
    public string EquipPC_Password { get; set; } = "";

    [JsonPropertyName("Equip_Code")]
    public string Equip_Code { get; set; } = "";

    [JsonPropertyName("Check_Time")]
    public string Check_Time { get; set; } = "";

    [JsonPropertyName("Manufacture_Code")]
    public string? Manufacture_Code { get; set; } = "";

    [JsonPropertyName("Lot_No")]
    public string Lot_No { get; set; } = "";

    [JsonPropertyName("Barcodes")]
    public List<MaterialUniqueCheckBarcode> Barcodes { get; set; } = [];
}

public sealed class MaterialUniqueCheckBarcode
{
    [JsonPropertyName("Material_Code")]
    public string Material_Code { get; set; } = "";

    [JsonPropertyName("Barcode")]
    public string Barcode { get; set; } = "";
}

public sealed class MaterialUniqueCheckResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }

    [JsonPropertyName("Data")]
    public List<MaterialUniqueCheckDataItem>? Data { get; set; }
}

public sealed class MaterialUniqueCheckDataItem
{
    [JsonPropertyName("Barcode")]
    public string? Barcode { get; set; }

    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }
}
