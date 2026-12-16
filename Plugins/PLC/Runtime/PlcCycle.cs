using System.Globalization;
using Contracts;
using global::PLC;

namespace Plugins.PLC;

internal sealed class PlcCycle(IPlcClient client, IPluginLogger logger, Action<PlcEvent> publish)
{
    public PlcConfiguration Settings { get; set; } = null!;
    public DateTimeOffset Now { get; set; }
    public Dictionary<PlcScanType, DateTimeOffset> UsageSince { get; } = [];
    public int LastState { get; set; } = -1;
    public DateTimeOffset StateStart { get; set; }
    public DateTimeOffset LastStateReport { get; set; } = DateTimeOffset.MinValue;

    public void Publish(PlcEvent item) => publish(item);

    public bool Read(AddrInfo address, out object[] values)
    {
        try
        {
            return client.Read(address, out values) && values.Length != 0;
        }
        catch (Exception ex)
        {
            logger.Debug($"PLC 读取 {address.AddrLabel} 失败：{ex.GetBaseException().Message}");
            values = [];
            return false;
        }
    }

    public bool Write(AddrInfo address, string value)
    {
        try
        {
            return client.Write(address, value);
        }
        catch (Exception ex)
        {
            logger.Debug($"PLC 写入 {address.AddrLabel} 失败：{ex.GetBaseException().Message}");
            return false;
        }
    }

    public static string AsText(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
}
