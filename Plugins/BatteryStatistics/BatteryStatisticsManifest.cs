namespace Plugins.BatteryStatistics;

public sealed class BatteryStatisticsManifest : Contracts.PluginManifestBase<BatteryStatisticsPlugin>
{
    public override string Id => "cy121.battery-statistics";
    public override string Name => "电芯产量统计";
    public override string Description => "按生产日和班次统计电芯产量";
    public override string Author => "CY121";
    public override string Version => "1.0.0";
}
