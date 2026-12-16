using Contracts;

namespace Plugins.PLC;

public sealed class PlcManifest : PluginManifestBase<PlcPlugin>
{
    public override string Id => "com.datacollection.plc";
    public override string Name => "PLC 通讯";
    public override string Description => "PLC 端口、CY121 通讯单元和独立通讯测试";
    public override string Author => "DataCollectionSystem";
    public override string Version => "1.0.0";
}
