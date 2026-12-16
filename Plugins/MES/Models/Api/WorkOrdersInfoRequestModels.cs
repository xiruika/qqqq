using System.Text.Json.Serialization;

namespace Plugins.MES.Models.Api;

public sealed class WorkOrdersInfoRequest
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

public sealed class WorkOrdersInfoResponse
{
    [JsonPropertyName("Return_Code")]
    public string? Return_Code { get; set; }

    [JsonPropertyName("Msg")]
    public string? Msg { get; set; }

    [JsonPropertyName("Data")]
    public List<WorkOrdersInfoLine>? Data { get; set; }
}

public sealed class WorkOrdersInfoLine
{
    [JsonPropertyName("LineCode")]
    public string? LineCode { get; set; }

    [JsonPropertyName("Plan_Codes")]
    public List<WorkOrdersInfoPlan>? Plan_Codes { get; set; }
}

public sealed class WorkOrdersInfoPlan
{
    [JsonPropertyName("Plan_Code")]
    public string? Plan_Code { get; set; }

    [JsonPropertyName("Manufacture_Codes")]
    public List<WorkOrdersInfoManufacture>? Manufacture_Codes { get; set; }

    [JsonPropertyName("MixLines")]
    public List<WorkOrdersInfoMixLine>? MixLines { get; set; }
}

public sealed class WorkOrdersInfoManufacture
{
    [JsonPropertyName("Manufacture_Code")]
    public string? Manufacture_Code { get; set; }

    [JsonPropertyName("Status")]
    public string? Status { get; set; }

    [JsonPropertyName("ProductCode")]
    public string? ProductCode { get; set; }

    [JsonPropertyName("OrderQuantity")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public decimal? OrderQuantity { get; set; }

    [JsonPropertyName("FINISH_QTY")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public decimal? FINISH_QTY { get; set; }

    // Excel 示例格式为 "yyyy-MM-dd H:mm:ss"，保留原始字符串格式。
    [JsonPropertyName("PlanStart")]
    public string? PlanStart { get; set; }

    [JsonPropertyName("PlanEnd")]
    public string? PlanEnd { get; set; }
}

public sealed class WorkOrdersInfoMixLine
{
    [JsonPropertyName("ProductCode")]
    public string? ProductCode { get; set; }

    [JsonPropertyName("CycleQty")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public decimal? CycleQty { get; set; }

    [JsonPropertyName("PriorityLevel")]
    public string? PriorityLevel { get; set; }
}
