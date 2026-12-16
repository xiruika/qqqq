namespace Plugins.PLC;

public abstract record PlcEvent(PlcPort Port, Guid UnitId, DateTimeOffset At);

public sealed record DeviceOrder(Guid UnitId, DateTimeOffset At, int DeviceId, int OrderId, long TriggerId)
    : PlcEvent(PlcPort.Signal, UnitId, At);

public sealed record DeviceFeedback(int DeviceId, int OrderId, bool Success, string Data,
    long? TriggerId = null, string? Reason = null);

public sealed record InboundBarcode(Guid UnitId, DateTimeOffset At, DeviceFeedback Feedback)
    : PlcEvent(PlcPort.Signal, UnitId, At);

public sealed record ScanRequested(Guid UnitId, DateTimeOffset At, int DeviceId, PlcScanType ScanType)
    : PlcEvent(PlcPort.Signal, UnitId, At);

public sealed record ScanMatched(Guid UnitId, DateTimeOffset At, int DeviceId, PlcScanType ScanType, string Barcode)
    : PlcEvent(PlcPort.Signal, UnitId, At);

public sealed record ComponentInstallRequested(Guid UnitId, DateTimeOffset At, PlcScanType ScanType, string Barcode)
    : PlcEvent(PlcPort.Signal, UnitId, At);

public enum PlcMaterialAction { Unload, Remove, ToolUsage }

public sealed record PlcMaterialReport(Guid UnitId, DateTimeOffset At, PlcScanType ScanType,
    PlcMaterialAction Action, string Barcode, string Quantity)
    : PlcEvent(PlcPort.Signal, UnitId, At);

public sealed record PermissionRequested(Guid UnitId, DateTimeOffset At, string Account)
    : PlcEvent(PlcPort.Signal, UnitId, At);

public sealed record EquipmentState(Guid UnitId, DateTimeOffset At, int State, DateTimeOffset? StartTime = null)
    : PlcEvent(PlcPort.Mes, UnitId, At);

public sealed record ProductionData(Guid UnitId, DateTimeOffset At, PlcDataKind Kind,
    IReadOnlyList<string> Values, bool SaveData)
    : PlcEvent(PlcPort.Mes, UnitId, At);

public sealed record MaterialConsumption(string Barcode, decimal Quantity, string UsedUp);

public sealed record CellExit(Guid UnitId, DateTimeOffset At, Guid RequestId, string Barcode, string InternalCode,
    string? ScanTime, string? NgType, IReadOnlyList<MaterialConsumption> Materials)
    : PlcEvent(PlcPort.Mes, UnitId, At);
