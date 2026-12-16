using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json.Serialization;
using global::PLC;

namespace Plugins.PLC;

internal sealed class PointConfiguration
{
    public string AddrLabel { get; set; } = "";
    public char SplitChar { get; set; } = ',';
    public Dictionary<string, string> Fields { get; set; } = [];
    [JsonIgnore]
    public bool IsConfigured => !string.IsNullOrWhiteSpace(AddrLabel);

    public AddrInfo CreateAddress(EPLCType protocol, bool includeLabel = true)
    {
        var address = NewAddress(protocol);
        var properties = GetFields(address).ToDictionary(property => property.Name);
        foreach (var key in Fields.Keys)
        {
            if (!properties.ContainsKey(key))
                throw new InvalidDataException($"{protocol} 不支持点位字段 {key}。");
        }

        // Type setters in the vendor library also set defaults for the wire format.
        foreach (var property in properties.Values.OrderBy(property => property.Name == "DataFormat" ? 1 : 0))
        {
            if (Fields.TryGetValue(property.Name, out var value))
                property.SetValue(address, ConvertField(property.PropertyType, value));
        }

        address.SplitChar = SplitChar;
        if (!includeLabel || !IsConfigured)
            return address;

        if (address is AddrInfo_OMRON_EIP eip)
        {
            if (eip.AddressType is < 0 or > 3 ||
                (eip.AddressType is 2 or 3 && (eip.LabelIndex < 0 || eip.LabelLength < 1 ||
                    (long)eip.LabelIndex + eip.LabelLength > int.MaxValue)) ||
                (eip.AddressType == 3 && (eip.StructArrIndex < 0 || eip.StructArrLength < 1 ||
                    (long)eip.StructArrIndex + eip.StructArrLength > int.MaxValue || !AddrLabel.Contains('.'))))
                throw new InvalidDataException("EIP 地址模式、数组索引或长度无效。");

            if (eip.StorageType.ToString() == "CHAR" && eip.DataType.ToString() != "STRING" ||
                eip.StorageType.ToString() == "VALUE" && eip.DataType.ToString() is not ("BOOL" or "INT" or "WORD" or "DINT" or "DWORD"))
                throw new InvalidDataException("EIP 字符点位使用 STRING，数值点位支持 BOOL、INT、WORD、DINT 和 DWORD。");
        }

        address.AddrLabel = AddrLabel;
        return address;
    }

    public void ValidateAndFillDefaults(EPLCType protocol)
    {
        var address = CreateAddress(protocol);
        foreach (var property in GetFields(address))
        {
            var value = Convert.ToString(property.GetValue(address), CultureInfo.InvariantCulture) ?? "";
            Fields.TryAdd(property.Name, value);
        }
    }

    public static int CountEipLabels(AddrInfo_OMRON_EIP point) =>
        ComFunc.CreateLabelList(point.AddrLabel, point.AddressType, point.StructArrIndex, point.StructArrLength,
            point.LabelIndex, point.LabelLength).Sum(group => group.Length);

    public static IEnumerable<PropertyInfo> GetFields(AddrInfo address) =>
        address.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(property => property.CanWrite && (property.PropertyType.IsValueType || property.PropertyType == typeof(string)));

    private static AddrInfo NewAddress(EPLCType protocol) =>
        AddrInfo.CreateInstance(protocol == EPLCType.MODBUS_ASCII ? EPLCType.MODBUS_RTU : protocol)
        ?? throw new InvalidDataException($"缺少 {protocol} 地址模型。");

    private static object ConvertField(Type type, string value)
    {
        if (!type.IsEnum)
            return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);

        if (!Enum.TryParse(type, value, ignoreCase: true, out var parsed) || !Enum.IsDefined(type, parsed))
            throw new InvalidDataException($"{type.Name} 不支持配置值 {value}。");
        return parsed;
    }
}
