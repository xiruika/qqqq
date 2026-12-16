using System;
using System.Collections.Generic;
using Contracts.Messaging;

namespace Contracts.Messages
{
    /// <summary>
    /// 所有跨插件消息的公共基类，自动生成消息 ID 和发生时间。
    /// 生产者可以在发布前用 with 覆盖 OccurredAt。
    /// </summary>
    public abstract record PluginMessage : IPluginMessage
    {
        public Guid MessageId { get; init; } = Guid.NewGuid();
        public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
    }

    // ---------------- PLC -> 业务插件的事件 ----------------

    [BusTopic("plc/device-order/v1")]
    public sealed record DeviceOrderMessage(
        Guid UnitId,
        int DeviceId,
        int OrderId,
        long TriggerId) : PluginMessage;

    [BusTopic("plc/inbound-barcode/v1")]
    public sealed record InboundBarcodeMessage(
        Guid UnitId,
        DeviceFeedbackMessage Feedback) : PluginMessage;

    [BusTopic("plc/scan-requested/v1")]
    public sealed record ScanRequestedMessage(
        Guid UnitId,
        int DeviceId,
        int ScanType) : PluginMessage;

    [BusTopic("plc/scan-matched/v1")]
    public sealed record ScanMatchedMessage(
        Guid UnitId,
        int DeviceId,
        int ScanType,
        string Barcode) : PluginMessage;

    [BusTopic("plc/component-install-requested/v1")]
    public sealed record ComponentInstallRequestedMessage(
        Guid UnitId,
        int ScanType,
        string Barcode) : PluginMessage;

    [BusTopic("plc/material-report/v1")]
    public sealed record MaterialReportMessage(
        Guid UnitId,
        int ScanType,
        string Action,
        string Barcode,
        string Quantity) : PluginMessage;

    [BusTopic("plc/permission-requested/v1")]
    public sealed record PermissionRequestedMessage(
        Guid UnitId,
        string Account) : PluginMessage;

    [BusTopic("plc/equipment-state/v1")]
    public sealed record EquipmentStateMessage(
        Guid UnitId,
        int State,
        DateTimeOffset? StartTime = null) : PluginMessage;

    [BusTopic("plc/production-record/v1")]
    public sealed record ProductionRecordMessage(
        string MachineNo,
        string Kind,
        IReadOnlyList<string> Values,
        bool SaveData) : PluginMessage;

    [BusTopic("plc/cell-exit/v1")]
    public sealed record CellExitMessage(
        Guid UnitId,
        Guid RequestId,
        string Barcode,
        string InternalCode,
        string? ScanTime,
        string? NgType,
        IReadOnlyList<MaterialConsumptionMessage> Materials,
        string? ArchivePath = null) : PluginMessage;

    public sealed record MaterialConsumptionMessage(
        string Barcode,
        decimal Quantity,
        string UsedUp);

    // ---------------- 设备 / 业务插件 -> MES 的事件 ----------------

    [BusTopic("plc/alarm-state/v1")]
    public sealed record AlarmStateMessage(
        Guid UnitId,
        string AlarmCode,
        int AlarmValue) : PluginMessage;

    [BusTopic("plc/process-data-snapshot/v1")]
    public sealed record ProcessDataSnapshotMessage(
        Guid UnitId,
        IReadOnlyList<ProcessDataParameterMessage> Parameters) : PluginMessage;

    public sealed record ProcessDataParameterMessage(
        string ParamCode,
        string ParamValue);

    [BusTopic("files/upload-succeeded/v1")]
    public sealed record FileUploadSucceededMessage(
        string WipCode,
        int Passed,
        string FilePath,
        string FileName,
        DateTimeOffset CollectTime) : PluginMessage;

    // ---------------- 业务插件 -> PLC 的命令/结果 ----------------

    [BusTopic("plc/device-feedback/v1")]
    public sealed record DeviceFeedbackMessage(
        int DeviceId,
        int OrderId,
        bool Success,
        string Data,
        bool NeedsInboundCheck = false,
        long? TriggerId = null,
        string? Reason = null) : PluginMessage;

    [BusTopic("plc/acquisition-result/v1")]
    public sealed record AcquisitionResultMessage(
        Guid UnitId,
        int Result,
        string Data) : PluginMessage;

    [BusTopic("plc/scan-result/v1")]
    public sealed record ScanResultMessage(
        int DeviceId,
        int ScanType,
        int Result,
        IReadOnlyList<string> Data) : PluginMessage;

    [BusTopic("plc/component-install-result/v1")]
    public sealed record ComponentInstallResultMessage(
        int ScanType,
        int Result,
        IReadOnlyList<string> Data) : PluginMessage;

    [BusTopic("plc/material-result/v1")]
    public sealed record MaterialResultMessage(
        int ScanType,
        string Action,
        int Result) : PluginMessage;

    [BusTopic("plc/permission-result/v1")]
    public sealed record PermissionResultMessage(
        int Result,
        string Permission,
        string UserName) : PluginMessage;

    [BusTopic("plc/process-parameters/v1")]
    public sealed record ProcessParametersMessage(
        IReadOnlyList<string> Values) : PluginMessage;

    [BusTopic("plc/cell-exit-result/v1")]
    public sealed record CellExitResultMessage(
        Guid RequestId,
        bool Online,
        bool BypassMode,
        string? ResponseCode,
        bool ReasonListIsNull,
        bool SaveOffline = false) : PluginMessage;
}
