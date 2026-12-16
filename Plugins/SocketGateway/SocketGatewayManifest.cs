using Contracts;

namespace Plugins.SocketGateway;

public sealed class SocketGatewayManifest : PluginManifestBase<SocketGatewayPlugin>
{
    public override string Id => "com.datacollection.socketgateway";
    public override string Name => "外设服务器";
    public override string Description => "兼容旧 MYSocket 客户端协议的外设 Socket 服务器，转发 PLC 指令并回传外设反馈与报警";
    public override string Author => "DataCollectionSystem";
    public override string Version => "1.0.0";
}
