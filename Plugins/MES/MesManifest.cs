using Contracts;

namespace Plugins.MES;

public sealed class MesManifest : PluginManifestBase<MesPlugin>
{
    public override string Id => "com.datacollection.mes";
    public override string Name => "MES 通讯";
    public override string Description => "MES HTTP 接口配置、连接检查和调用能力";
    public override string Author => "DataCollectionSystem";
    public override string Version => "1.0.0";
}
