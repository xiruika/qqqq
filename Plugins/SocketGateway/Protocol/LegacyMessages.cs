namespace Plugins.SocketGateway.Protocol;

/// <summary>与旧 MYSocket.SocketTransferDataKit 对应的消息基类。</summary>
internal abstract class LegacyMessage
{
    public int DeviceID { get; set; }
}

/// <summary>与旧 MYSocket.OrderInfoDataKit 字段一致。</summary>
internal sealed class OrderInfoMessage : LegacyMessage
{
    public int OrderID { get; set; }
    public int TriggerID { get; set; }
    public bool Result { get; set; }
    public string? Reason { get; set; }
    public string? Data { get; set; }
}

/// <summary>与旧 MYSocket.EquipAlarmDataKit 字段一致。</summary>
internal sealed class EquipAlarmMessage : LegacyMessage
{
    public List<AlarmDetail>? AlarmDetailDataList { get; set; }
}

/// <summary>与旧 MYSocket.AlarmDetailDataKit 字段一致。</summary>
internal sealed class AlarmDetail
{
    public string? Address { get; set; }
    public string? Station { get; set; }
    public string? AlarmType { get; set; }
    public string? Describe { get; set; }
    public bool IsRiseEdge { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
}
