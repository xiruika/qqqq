using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml.Linq;

namespace Plugins.SocketGateway.Configuration;

internal sealed class SocketGatewayConfiguration
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public int Version { get; set; } = 1;
    public string ListenIp { get; set; } = "127.0.0.1";
    public int ListenPort { get; set; } = 8001;
    public int MaxClients { get; set; } = 10;
    public bool NeedsInboundCheck { get; set; }
    public List<int> NeedsInboundCheckDevices { get; set; } = [];

    public SocketGatewayConfiguration Copy() => new()
    {
        Version = Version,
        ListenIp = ListenIp,
        ListenPort = ListenPort,
        MaxClients = MaxClients,
        NeedsInboundCheck = NeedsInboundCheck,
        NeedsInboundCheckDevices = [.. (NeedsInboundCheckDevices ?? [])]
    };

    public void Validate()
    {
        if (Version != 1)
            throw new InvalidDataException($"不支持的 Socket 网关配置版本 {Version}。");

        var ip = (ListenIp ?? "").Trim();
        if (!IPAddress.TryParse(ip, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
            throw new InvalidDataException("监听地址必须是有效的 IPv4 地址。");

        if (ListenPort is < 1 or > 65535)
            throw new InvalidDataException("监听端口必须在 1–65535 之间。");

        if (MaxClients is < 1 or > 256)
            throw new InvalidDataException("最大客户端数必须在 1–256 之间。");

        NeedsInboundCheckDevices ??= [];
    }

    public static SocketGatewayConfiguration Load(string filename)
    {
        if (!File.Exists(filename))
            throw new FileNotFoundException($"未找到外设服务器配置文件 {filename}。", filename);

        SocketGatewayConfiguration configuration;
        try
        {
            using var stream = File.OpenRead(filename);
            configuration = JsonSerializer.Deserialize<SocketGatewayConfiguration>(stream, JsonOptions)
                ?? throw new InvalidDataException("外设服务器配置为空。");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"外设服务器配置文件格式无效：{ex.Message}", ex);
        }

        configuration.Validate();
        return configuration;
    }

    public void Save(string filename)
    {
        Validate();
        var temporaryFile = filename + ".tmp";
        try
        {
            File.WriteAllText(
                temporaryFile,
                JsonSerializer.Serialize(this, JsonOptions) + Environment.NewLine,
                new UTF8Encoding(false));
            if (File.Exists(filename))
                File.Replace(temporaryFile, filename, filename + ".bak");
            else
                File.Move(temporaryFile, filename);
        }
        finally
        {
            if (File.Exists(temporaryFile))
                File.Delete(temporaryFile);
        }
    }

    public static bool TryImportLegacyXml(string xmlPath, out SocketGatewayConfiguration? configuration, out string? error)
    {
        configuration = null;
        error = null;
        try
        {
            if (!File.Exists(xmlPath))
                return false;

            var document = XDocument.Load(xmlPath);
            var root = document.Root;
            if (root is null || !string.Equals(root.Name.LocalName, "NetInfo", StringComparison.OrdinalIgnoreCase))
            {
                error = "旧配置根节点不是 NetInfo。";
                return false;
            }

            var ip = (root.Element("NetIP")?.Value ?? "").Trim();
            if (!int.TryParse((root.Element("NetPort")?.Value ?? "").Trim(), out var port))
            {
                error = "旧配置缺少有效的 NetPort。";
                return false;
            }

            var candidate = new SocketGatewayConfiguration { ListenIp = ip, ListenPort = port };
            candidate.Validate();
            configuration = candidate;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
