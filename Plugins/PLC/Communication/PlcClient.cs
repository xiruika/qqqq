using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Contracts;
using TwinCAT.Ads;
using global::PLC;

namespace Plugins.PLC;

internal interface IPlcClient : IDisposable
{
    bool Connected { get; }
    string Diagnostics { get; }
    bool Connect();
    bool Reconnect();
    bool Read(AddrInfo address, out object[] values);
    bool Write(AddrInfo address, string value);
}

internal sealed class PlcLibraryClient : IPlcClient
{
    private static readonly Lazy<bool> AdsLoader = new(ConfigureAdsLoader);
    private readonly BaseCom _client;
    private readonly IPluginLogger _logger;

    private PlcLibraryClient(BaseCom client, IPluginLogger logger)
    {
        _client = client;
        _logger = logger;
        _client.MessageCallBackEvent += OnMessage;
    }

    public static IPlcClient Create(string name, ConnectionConfiguration connection, IPluginLogger logger)
    {
        connection.Validate();
        if (connection.PlcType == EPLCType.MODBUS_ASCII)
            return new ModbusAsciiClient(connection);
        if (connection.PlcType == EPLCType.BECKHOFF_ADS)
            _ = AdsLoader.Value;

        var parameters = connection.ToLibraryParameters();
        var client = BaseCom.CreateInstance(name, parameters)
            ?? throw new InvalidOperationException($"无法创建 {connection.PlcType} 客户端。");
        if (!client.SetParams(parameters))
        {
            client.Close();
            throw new InvalidOperationException($"{name} 的 {connection.PlcType} 连接参数被协议库拒绝。");
        }
        return new PlcLibraryClient(client, logger);
    }

    public bool Connected => _client.Connected;
    public string Diagnostics => $"耗时 {_client.OptionTime}\n请求 {_client.RequestFormat}\n响应 {_client.ResponseFormat}";
    public bool Connect() => _client.Connect();
    public bool Reconnect() => _client.Reconnect();

    public bool Read(AddrInfo address, out object[] values)
    {
        object[] buffer = [];
        var success = _client.Read(ref buffer, address);
        values = buffer ?? [];
        return success;
    }

    public bool Write(AddrInfo address, string value) => _client.Write(address, value);

    public void Dispose()
    {
        _client.MessageCallBackEvent -= OnMessage;
        _client.Close();
    }

    private void OnMessage(object sender, MessageCallBackEventArgs args)
    {
        if ((args.type & (BaseCom.MSG_TYPE_ALARM | BaseCom.MSG_TYPE_ERROR)) != 0)
            _logger.Debug($"{args.source} {args.describe}");
    }

    private static bool ConfigureAdsLoader()
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("当前 TcAdsDll.dll 需要 x64 宿主。");

        var ads = typeof(TcAdsClient).Assembly;
        var library = new Lazy<IntPtr>(() => NativeLibrary.Load(
            Path.Combine(Path.GetDirectoryName(ads.Location)!, "TcAdsDll.dll")));
        NativeLibrary.SetDllImportResolver(ads, (name, _, _) =>
            string.Equals(Path.GetFileNameWithoutExtension(name), "TcAdsDll", StringComparison.OrdinalIgnoreCase)
                ? library.Value : IntPtr.Zero);
        if (AssemblyLoadContext.GetLoadContext(ads) is { IsCollectible: true } context)
        {
            context.Unloading += _ =>
            {
                if (library.IsValueCreated)
                    NativeLibrary.Free(library.Value);
            };
        }
        return true;
    }
}
