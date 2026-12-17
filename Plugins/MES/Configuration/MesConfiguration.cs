using System.IO;
using System.Text.Json;

namespace Plugins.MES.Configuration;

public sealed class MesConfiguration
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static readonly IReadOnlyList<string> EndpointNames =
    [
        "Heartbeat",
        "StateAndStopReasonUpload",
        "AlarmUpload",
        "ProcessDataUpload",
        "ToolingUsageUpload",
        "File_PathUpload",
        "LoginCheck",
        "RawMaterialFeedingCheck",
        "WIPFeedingCheck",
        "WIPInStationCheck",
        "TrayCodeFeedingCheck",
        "WIPRepeatabilitycheck",
        "MaterialUniqueCheck",
        "DataRequestOperation",
        "RequestWipNo",
        "GenerateWipNo",
        "ResultDataUploadElectrode",
        "ResultDataUploadAssembly",
        "StepResultDataUploadAssembly",
        "SortResultDataUploadAssembly",
        "TraycodeCheck",
        "BindingCellCheck",
        "CellBinding",
        "TraycodeInStation",
        "TraycodeOutStation",
        "NGCellOut",
        "CellUnbinding",
        "WorkOrdersInfoRequest"
    ];

    public int Version { get; set; } = 1;
    public string BaseUrl { get; set; } = "";
    public string EquipPcId { get; set; } = "";
    public string EquipPcPassword { get; set; } = "";
    public string EquipCode { get; set; } = "";
    public int TimeoutMs { get; set; } = 10000;
    public bool Enabled { get; set; } = true;
    public bool HeartbeatEnabled { get; set; } = true;
    public int HeartbeatIntervalMs { get; set; } = 10000;
    public bool ProcessDataUploadEnabled { get; set; } = true;
    public int ProcessDataUploadIntervalMs { get; set; } = 5000;
    public Dictionary<string, string> Endpoints { get; set; } = CreateDefaultEndpoints();

    public MesConfiguration Copy()
    {
        var copy = (MesConfiguration)MemberwiseClone();
        copy.Endpoints = Endpoints is null
            ? CreateDefaultEndpoints()
            : new Dictionary<string, string>(Endpoints, StringComparer.Ordinal);
        return copy;
    }

    public string GetEndpointPath(string interfaceName)
    {
        if (Endpoints is not null && Endpoints.TryGetValue(interfaceName, out var configuredPath))
            return configuredPath?.Trim() ?? "";
        return "/api/" + interfaceName;
    }

    public static string NormalizeEndpointPath(string path)
    {
        var trimmed = path.Trim();
        if (trimmed.Length == 0)
            throw new InvalidDataException("MES 接口地址不能为空。");
        if (!trimmed.StartsWith('/'))
            trimmed = "/" + trimmed;
        if (trimmed.StartsWith("//", StringComparison.Ordinal))
            throw new InvalidDataException($"MES 接口地址无效：{path}。");
        return trimmed;
    }

    public static MesConfiguration Load(string filename)
    {
        using var stream = File.OpenRead(filename);
        var configuration = JsonSerializer.Deserialize<MesConfiguration>(stream, JsonOptions)
            ?? throw new InvalidDataException("MES 配置为空。");
        if (configuration.Version != 1)
            throw new InvalidDataException($"不支持的 MES 配置版本 {configuration.Version}。");
        configuration.Validate(requireCredentials: false);
        return configuration;
    }

    public void Save(string filename)
    {
        Validate(requireCredentials: true);
        var temporaryFile = filename + ".tmp";
        try
        {
            File.WriteAllText(temporaryFile, JsonSerializer.Serialize(this, JsonOptions));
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

    public IReadOnlyList<string> GetMissingFields()
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(BaseUrl))
            missing.Add("MES 服务地址");
        if (string.IsNullOrWhiteSpace(EquipPcId))
            missing.Add("上位机账号");
        if (string.IsNullOrWhiteSpace(EquipPcPassword))
            missing.Add("上位机密码");
        if (string.IsNullOrWhiteSpace(EquipCode))
            missing.Add("设备编码");
        return missing;
    }

    public void Validate(bool requireCredentials)
    {
        if (Version != 1)
            throw new InvalidDataException($"不支持的 MES 配置版本 {Version}。");
        if (TimeoutMs is < 100 or > 600000)
            throw new InvalidDataException("请求超时时间必须在 100–600000 毫秒之间。");
        if (HeartbeatIntervalMs is < 100 or > 3600000)
            throw new InvalidDataException("Heartbeat 周期必须在 100–3600000 毫秒之间。");
        if (ProcessDataUploadIntervalMs is < 100 or > 3600000)
            throw new InvalidDataException("过程参数上传周期必须在 100–3600000 毫秒之间。");

        var baseUrl = BaseUrl.Trim();
        if (baseUrl.Length > 0)
        {
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new InvalidDataException("MES 服务地址必须是有效的 http/https 地址。");
            }

            if (!string.IsNullOrEmpty(uri.UserInfo))
                throw new InvalidDataException("MES 服务地址不能包含账号密码。");
        }

        foreach (var interfaceName in EndpointNames)
        {
            var path = GetEndpointPath(interfaceName);
            if (string.IsNullOrWhiteSpace(path))
                throw new InvalidDataException($"MES 接口地址不能为空：{interfaceName}。");
            NormalizeEndpointPath(path);
        }

        if (requireCredentials)
        {
            var missing = GetMissingFields();
            if (missing.Count > 0)
                throw new InvalidDataException("MES 配置不完整，请填写：" + string.Join("、", missing) + "。");
        }
    }

    private static Dictionary<string, string> CreateDefaultEndpoints()
    {
        var endpoints = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var interfaceName in EndpointNames)
            endpoints[interfaceName] = "/api/" + interfaceName;
        return endpoints;
    }
}
