using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using global::PLC;

namespace Plugins.PLC;

public enum PlcPort { Signal, Mes }

public enum PlcUnitKind
{
    AcqSignal = 0, HeartBeat = 1, ScanSignal = 2, LimitVerify = 3,
    EquipState = 4, ReadMData = 5, CodeReplace = 6, CompInstall = 7,
    UnloadReport = 8, CompRemoval = 9, ObtainProcPar = 10
}

public enum PlcDataKind { Coil, Battery, Exclude }

internal sealed class PlcConfiguration
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public int Version { get; set; } = 1;
    public string MachineNo { get; set; } = "";
    public bool IsSaveData { get; set; } = true;
    public bool EnableObtainParam { get; set; }
    public int UploadStateTimeSpan { get; set; } = 60;
    public int UploadToolUsageTimeSpan { get; set; } = 60;
    public PortConfiguration Signal { get; set; } = new();
    public PortConfiguration Mes { get; set; } = new();
    public ConnectionConfiguration TestConnection { get; set; } = new();
    public PointConfiguration TestPoint { get; set; } = new();

    public PortConfiguration For(PlcPort port) => port == PlcPort.Signal ? Signal : Mes;

    public PlcConfiguration Copy() => JsonSerializer.Deserialize<PlcConfiguration>(Serialize(this), JsonOptions)!;

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);

    public static PlcConfiguration Load(string filename)
    {
        if (!File.Exists(filename))
            throw new FileNotFoundException($"未找到 PLC 配置文件 {filename}。请重新构建部署插件。", filename);

        using var stream = File.OpenRead(filename);
        var configuration = JsonSerializer.Deserialize<PlcConfiguration>(stream, JsonOptions)
            ?? throw new InvalidDataException("PLC 配置为空。");
        configuration.ValidateAndFillDefaults();
        return configuration;
    }

    public void ValidateAndFillDefaults()
    {
        if (Version != 1)
            throw new InvalidDataException($"不支持的 PLC 配置版本 {Version}。");
        if (UploadStateTimeSpan <= 0 || UploadToolUsageTimeSpan <= 0)
            throw new InvalidDataException("状态及寿命上报间隔必须大于 0 秒。");

        foreach (var port in Enum.GetValues<PlcPort>())
        {
            var settings = For(port);
            settings.Connection.Validate();
            if (settings.CycleTime <= 0)
                throw new InvalidDataException($"{port} 的轮询周期必须大于 0 ms。");

            var ids = new HashSet<Guid>();
            var scanTypes = new HashSet<int>();
            foreach (var unit in settings.Units)
            {
                var definition = UnitCatalog.Get(unit.Kind);
                if (definition.Port != port || unit.Id == Guid.Empty || !ids.Add(unit.Id) ||
                    string.IsNullOrWhiteSpace(unit.Name))
                    throw new InvalidDataException($"{port} 单元的类型、名称或标识无效。");

                foreach (var parameter in definition.Options)
                {
                    unit.Parameters.TryAdd(parameter.Key, parameter.DefaultValue);
                    parameter.Validate(unit);
                }
                if (unit.Kind is PlcUnitKind.ScanSignal or PlcUnitKind.CompInstall)
                {
                    var scanType = unit.Number("ScanType");
                    if (unit.Kind == PlcUnitKind.CompInstall ? scanType >= (int)PlcScanType.None : scanType < (int)PlcScanType.None)
                        throw new InvalidDataException($"{port} 的扫码类型 {scanType} 与单元类型不匹配。");
                    if (!scanTypes.Add(scanType))
                        throw new InvalidDataException($"{port} 的扫码类型 {scanType} 重复。");
                }

                foreach (var name in definition.PointNames.Keys)
                    unit.Points.TryAdd(name, new PointConfiguration());

                foreach (var (name, point) in unit.Points)
                {
                    if (!definition.PointNames.ContainsKey(name))
                        throw new InvalidDataException($"{unit.Name} 的点位字段 {name} 无效。");
                    try
                    {
                        point.ValidateAndFillDefaults(settings.Connection.PlcType);
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidDataException($"{port} / {unit.Name} / {name}：{ex.GetBaseException().Message}", ex);
                    }
                }
            }
        }

        TestConnection.Validate();
        TestPoint.ValidateAndFillDefaults(TestConnection.PlcType);
    }

    public void Save(string filename)
    {
        ValidateAndFillDefaults();
        var temporaryFile = filename + ".tmp";
        try
        {
            File.WriteAllText(temporaryFile, Serialize(this));
            if (File.Exists(filename))
                File.Replace(temporaryFile, filename, filename + ".bak");
            else
                File.Move(temporaryFile, filename);
        }
        finally
        {
            File.Delete(temporaryFile);
        }
    }
}

internal sealed class PortConfiguration
{
    public bool PollEnabled { get; set; }
    public int CycleTime { get; set; } = 250;
    public bool EnableCycleLog { get; set; }
    public ConnectionConfiguration Connection { get; set; } = new();
    public List<UnitConfiguration> Units { get; set; } = [];

    public void ChangeProtocol(EPLCType protocol)
    {
        if (Connection.PlcType == protocol)
            return;
        Connection.PlcType = protocol;
        foreach (var unit in Units)
            unit.Points = UnitCatalog.Get(unit.Kind).NewPoints();
    }
}

internal sealed class ConnectionConfiguration
{
    public EPLCType PlcType { get; set; } = EPLCType.OMRON_EIP;
    public string RemoteIP { get; set; } = "127.0.0.1";
    public int RemotePort { get; set; } = 44818;
    public string LocalIP { get; set; } = "127.0.0.1";
    public int LocalPort { get; set; }
    public bool IsBindLocal { get; set; }
    public int PingNum { get; set; } = 3;
    public int PingTimeOut { get; set; } = 3000;
    public string PortName { get; set; } = "COM1";
    public int BaudRate { get; set; } = 9600;
    public Parity Parity { get; set; } = Parity.None;
    public int DataBits { get; set; } = 8;
    public StopBits StopBits { get; set; } = StopBits.One;

    [JsonIgnore]
    public bool IsSerial => PlcType is EPLCType.MODBUS_RTU or EPLCType.MODBUS_ASCII;

    [JsonIgnore]
    public bool SupportsLocalBind => PlcType is EPLCType.MELSEC_MC or EPLCType.OMRON_EIP or EPLCType.MODBUS_TCP;

    public void Validate()
    {
        if (!Enum.IsDefined(PlcType))
            throw new InvalidDataException("不支持的 PLC 协议编号。");

        if (IsSerial)
        {
            if (string.IsNullOrWhiteSpace(PortName) || BaudRate <= 0 || DataBits is < 5 or > 8 ||
                !Enum.IsDefined(Parity) || StopBits is not (StopBits.One or StopBits.Two or StopBits.OnePointFive))
                throw new InvalidDataException("串口参数无效。数据位须为 5–8，停止位须为 1、1.5 或 2。");
            return;
        }

        if (RemotePort is < 1 or > 65535)
            throw new InvalidDataException("远端端口须为 1–65535。");

        if (PlcType == EPLCType.BECKHOFF_ADS)
        {
            var segments = RemoteIP.Split('.');
            if (segments.Length != 6 || segments.Any(part =>
                    !byte.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
                throw new InvalidDataException("AMS Net ID 必须包含六段 0–255 的十进制数字。");
            return;
        }

        if (!IsIpv4(RemoteIP) || (SupportsLocalBind && IsBindLocal && !IsIpv4(LocalIP)))
            throw new InvalidDataException("远端 IP 和已启用的绑定 IP 须为 IPv4。");
        if (SupportsLocalBind && IsBindLocal && LocalPort is < 0 or > 65535)
            throw new InvalidDataException("本地端口须为 0–65535。");
        if (PingNum <= 0 || PingTimeOut <= 0)
            throw new InvalidDataException("TCP 协议的 Ping 次数和超时必须大于 0。");
    }

    public EthernetStruct ToLibraryParameters() => new()
    {
        PlcType = PlcType, RemoteIP = RemoteIP, RemotePort = RemotePort,
        LocalIP = LocalIP, LocalPort = LocalPort, IsBindLocal = SupportsLocalBind && IsBindLocal,
        PingNum = PingNum, PingTimeOut = PingTimeOut, PortName = PortName,
        BaudRate = BaudRate, Parity = Parity, DataBits = DataBits, StopBits = StopBits
    };

    private static bool IsIpv4(string value) =>
        value.Split('.').Length == 4 && IPAddress.TryParse(value, out var address) &&
        address.AddressFamily == AddressFamily.InterNetwork;
}

internal sealed class UnitConfiguration : INotifyPropertyChanged
{
    private string _name = "";
    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; set; } = Guid.NewGuid();
    public PlcUnitKind Kind { get; set; }
    public string Name
    {
        get => _name;
        set
        {
            if (_name == value)
                return;
            _name = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
        }
    }
    public bool Enabled { get; set; } = true;
    public Dictionary<string, string> Parameters { get; set; } = [];
    public Dictionary<string, PointConfiguration> Points { get; set; } = [];

    public string Value(string name) =>
        Parameters.TryGetValue(name, out var value) ? value : UnitCatalog.Get(Kind).Default(name);
    public bool Flag(string name) => bool.Parse(Value(name));
    public int Number(string name) => int.Parse(Value(name), CultureInfo.InvariantCulture);
}
