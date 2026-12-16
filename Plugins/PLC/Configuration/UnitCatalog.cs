using System.Globalization;
using System.IO;

namespace Plugins.PLC;

internal sealed record UnitOption(string Key, string Label, string DefaultValue, Type ValueType)
{
    public void Validate(UnitConfiguration unit)
    {
        var value = unit.Value(Key);
        if (ValueType == typeof(bool) && !bool.TryParse(value, out _) ||
            ValueType == typeof(int) && !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ||
            ValueType.IsEnum && (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ||
                                !Enum.IsDefined(ValueType, number)))
            throw new InvalidDataException($"{unit.Name} 的{Label}无效。");
    }
}

public enum PlcScanType
{
    CodeTapeCut = -9, E_SepaCut = -8, D_SepaCut = -7, C_SepaCut = -6,
    CatElecCut = -5, CatTabCut = -4, AnoElecCut = -3, AnoTabCut = -2, None = -1,
    AnoCoil = 0, CatCoil = 1, C_Sepa = 2, D_Sepa = 3, E_Sepa = 4,
    C_Tape = 5, D_Tape = 6, E_Tape = 7, AnoOrder = 8, CatOrder = 9,
    C_Tape2 = 10, D_Tape2 = 11, E_Tape2 = 12, AnoCoil2 = 13, CatCoil2 = 14,
    C_Sepa2 = 15, D_Sepa2 = 16, E_Sepa2 = 17
}

internal sealed record UnitDefinition(PlcUnitKind Kind, PlcPort Port, string Name,
    IReadOnlyDictionary<string, string> PointNames, UnitOption[] Options)
{
    public override string ToString() => Name;
    public string Default(string key) => Options.First(option => option.Key == key).DefaultValue;
    public Dictionary<string, PointConfiguration> NewPoints() =>
        PointNames.Keys.ToDictionary(key => key, _ => new PointConfiguration());

    public UnitConfiguration Create() => new()
    {
        Kind = Kind,
        Name = Name,
        Parameters = Options.ToDictionary(option => option.Key, option => option.DefaultValue),
        Points = NewPoints()
    };
}

internal static class UnitCatalog
{
    private static readonly UnitOption Reset = On("IsReset", "触发复位");
    private static readonly UnitOption Filter = Int("FoolProofTime", "防呆间隔 ms", 5000);
    private static readonly UnitOption Device = Int("DeviceID", "外设编号", -1);
    private static readonly UnitOption ScanType = new("ScanType", "扫码类型", "-1", typeof(PlcScanType));
    private static readonly UnitOption CodeLength = Int("CodeLength", "条码最小长度", -1);
    private static readonly UnitOption SendResult = Off("IsSendResult", "写结果");
    private static readonly UnitOption SendQty = Off("IsSendQty", "写数量");
    private static readonly UnitOption SendUnload = Off("IsSendUnloadResult", "写下料结果");
    private static readonly UnitOption SendRemoval = Off("IsSendRemovalResult", "写下机结果");

    private static readonly UnitDefinition[] Definitions =
    [
        Signal(PlcUnitKind.AcqSignal, "信号读取", Points(
            ("Address_Acq", "触发"), ("Address_Result", "结果"), ("Address_Data", "外设数据")),
            Reset, Device, Int("OrderID", "命令编号", -1), SendResult, Int("DataLength", "原始数据长度", -1),
            Off("IsSendData", "写数据"), Off("IsDataProcess", "重排数据"),
            new("DataProcessMode", "重排索引", "", typeof(string))),
        Signal(PlcUnitKind.HeartBeat, "心跳信号", Points(("Address_Send", "心跳")),
            Int("CycleTime", "心跳周期 ms", 250)),
        Signal(PlcUnitKind.ScanSignal, "扫码信号", Points(
            ("Address_Acq", "扫码触发"), ("Address_Unload", "下料触发"),
            ("Address_UnloadCode", "下料条码"), ("Address_UnloadQty", "下料余量"),
            ("Address_Result", "上料结果"), ("Address_Data", "上料条码"),
            ("Address_Qty", "上料余量"), ("Address_UnloadResult", "下料结果")),
            Reset, Filter, Device, ScanType, CodeLength, SendResult, Off("IsSendData", "写上料条码"), SendQty, SendUnload),
        Signal(PlcUnitKind.LimitVerify, "权限校验", Points(
            ("Address_Verify", "校验触发"), ("Address_Logout", "注销触发"),
            ("Address_UserID", "用户账号"), ("Address_Result", "校验结果"),
            ("Address_Limit", "权限"), ("Address_UserName", "用户名")),
            Int("ID_MaxLength", "账号最大长度", 0), SendResult, Off("IsSendLimit", "写权限"), Off("IsSendUserName", "写用户名")),
        Signal(PlcUnitKind.CompInstall, "零部件上下机", Points(
            ("Address_Acq", "扫码触发"), ("Address_Install", "上机触发"), ("Address_ComponentCode", "上机输入条码"),
            ("Address_Removal", "下机触发"), ("Address_RemovalCode", "下机条码"), ("Address_RemovalState", "下机状态"),
            ("Address_RemovalQty", "已用次数读取"), ("Address_InstallResult", "上机结果"), ("Address_Data", "上机条码反馈"),
            ("Address_MaxQty", "最大次数"), ("Address_AlertQty", "预警次数"), ("Address_UsedQty", "已用次数反馈"),
            ("Address_RemovalResult", "下机结果")),
            Reset, Filter, Device, ScanType, CodeLength, Off("IsSendInstallResult", "写上机结果"),
            Off("IsSendCode", "写上机条码"), SendQty, SendRemoval),
        Signal(PlcUnitKind.UnloadReport, "设备下料", Points(
            ("Address_Unload", "下料触发"), ("Address_Code", "下料条码"), ("Address_Qty", "下料余量"),
            ("Address_FeedType", "物料类型"), ("Address_UnloadResult", "下料结果")),
            On("IsResetUnload", "下料触发复位"), SendUnload),
        Signal(PlcUnitKind.CompRemoval, "零部件下机", Points(
            ("Address_Removal", "下机触发"), ("Address_Code", "下机条码"), ("Address_State", "下机状态"),
            ("Address_FeedType", "零部件类型"), ("Address_RemovalResult", "下机结果")),
            On("IsResetRemoval", "下机触发复位"), SendRemoval),
        Signal(PlcUnitKind.ObtainProcPar, "设备参数下发", Points(("Address_ObtainPar", "工艺参数组"))),
        new(PlcUnitKind.EquipState, PlcPort.Mes, "设备状态读取", Points(("Addr_EquipState", "设备状态")), []),
        new(PlcUnitKind.ReadMData, PlcPort.Mes, "MES 数据读取", Points(
            ("Addr_TriggerReadData", "取数触发"), ("Addr_ReadIntData", "数值数据块"), ("Addr_ReadStrData", "字符数据块")),
            [new("DataType", "MES 数据类型", "0", typeof(PlcDataKind)), Reset]),
        new(PlcUnitKind.CodeReplace, PlcPort.Mes, "电芯码读取替换", Points(
            ("Addr_TriggerReadData", "出站触发"), ("Addr_ReadCodeData", "正式电芯码"), ("Addr_ReadNumData", "内部电芯码"),
            ("Addr_CodeScanTime", "扫码时间"), ("Addr_MaterialCode", "物料条码"),
            ("Addr_MaterialUseQty", "物料消耗量"), ("Addr_MaterialUseUp", "物料用完标志"),
            ("Addr_BatteryNGType", "电芯 NG 类型"), ("Addr_ReadFinishFlag", "出站结果")),
            [Reset])
    ];

    public static IEnumerable<UnitDefinition> For(PlcPort port) => Definitions.Where(definition => definition.Port == port);
    public static UnitDefinition Get(PlcUnitKind kind) => Definitions.FirstOrDefault(definition => definition.Kind == kind)
        ?? throw new InvalidDataException($"不支持的 PLC 单元类型 {kind}。");

    private static UnitDefinition Signal(PlcUnitKind kind, string name,
        Dictionary<string, string> points, params UnitOption[] options) =>
        new(kind, PlcPort.Signal, name, points, options);

    private static Dictionary<string, string> Points(params (string Key, string Label)[] fields) =>
        fields.ToDictionary(field => field.Key, field => field.Label);

    private static UnitOption On(string key, string label) => new(key, label, "true", typeof(bool));
    private static UnitOption Off(string key, string label) => new(key, label, "false", typeof(bool));
    private static UnitOption Int(string key, string label, int value) =>
        new(key, label, value.ToString(CultureInfo.InvariantCulture), typeof(int));
}
