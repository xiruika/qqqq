using System.Globalization;
using System.IO.Ports;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using global::PLC;

namespace Plugins.PLC;

internal sealed class PlcEditorForm : Grid
{
    private readonly HashSet<TextBox> _invalid = [];

    public PlcEditorForm()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(155) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
    }

    public bool IsValid => _invalid.Count == 0;

    public void Text(string label, string value, Action<string> set, Func<string, bool>? check = null)
    {
        var textbox = new TextBox { Text = value, MinWidth = 115, MaxWidth = 600 };
        textbox.TextChanged += (_, _) =>
        {
            if (check == null || check(textbox.Text))
            {
                _invalid.Remove(textbox);
                textbox.ClearValue(Control.BorderBrushProperty);
                set(textbox.Text);
            }
            else
            {
                _invalid.Add(textbox);
                textbox.BorderBrush = Brushes.IndianRed;
            }
        };
        Add(label, textbox);
    }

    public void Integer(string label, int value, Action<int> set) =>
        Text(label, value.ToString(CultureInfo.InvariantCulture),
            text => set(int.Parse(text, CultureInfo.InvariantCulture)),
            text => int.TryParse(text, CultureInfo.InvariantCulture, out _));

    public void Check(string label, bool value, Action<bool> set)
    {
        var control = new CheckBox { IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
        control.Checked += (_, _) => set(true);
        control.Unchecked += (_, _) => set(false);
        Add(label, control);
    }

    public void Choice<T>(string label, IEnumerable<T> values, T selected, Action<T> set)
    {
        var control = new ComboBox { ItemsSource = values, SelectedItem = selected, MinWidth = 115, MaxWidth = 600 };
        control.SelectionChanged += (_, _) =>
        {
            if (control.SelectedItem is T item)
                set(item);
        };
        Add(label, control);
    }

    private void Add(string label, FrameworkElement value)
    {
        var row = RowDefinitions.Count;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var caption = new Label
        {
            Content = label, Margin = new Thickness(0, 2, 6, 2), Target = value,
            Padding = new Thickness(0, 3, 0, 0), Foreground = PlcTheme.Ink2Brush,
            FontFamily = PlcTheme.UiFont, FontSize = 13
        };
        value.Margin = new Thickness(0, 2, 0, 2);
        value.HorizontalAlignment = HorizontalAlignment.Stretch;
        SetRow(caption, row);
        SetRow(value, row);
        SetColumn(value, 1);
        Children.Add(caption);
        Children.Add(value);
    }

    public static PlcEditorForm Address(EPLCType protocol, PointConfiguration point, Action refresh)
    {
        var form = new PlcEditorForm();
        form.Text("PLC 地址 / 标签", point.AddrLabel, value => point.AddrLabel = value);
        form.Text("值分隔符", point.SplitChar.ToString(), value => point.SplitChar = value[0], value => value.Length == 1);

        var address = point.CreateAddress(protocol, includeLabel: false);
        foreach (var property in PointConfiguration.GetFields(address))
        {
            var key = property.Name;
            var type = property.PropertyType;
            var initial = property.GetValue(address);
            if (type.IsEnum)
            {
                form.Choice(key, Enum.GetValues(type).Cast<object>(), initial!, value =>
                {
                    point.Fields[key] = value.ToString()!;
                    if (key == "DataType" && protocol is EPLCType.MODBUS_RTU or EPLCType.MODBUS_ASCII or EPLCType.MODBUS_TCP)
                    {
                        point.Fields.Remove("DataFormat");
                        refresh();
                    }
                });
            }
            else if (key == "AddressType" && protocol == EPLCType.OMRON_EIP)
            {
                form.Choice(key, Enumerable.Range(0, 4), (int)initial!,
                    value => point.Fields[key] = value.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                form.Text(key, Convert.ToString(initial, CultureInfo.InvariantCulture) ?? "",
                    value => point.Fields[key] = value, type == typeof(string) ? null : value => IsScalar(value, type));
            }
        }
        return form;
    }

    internal static bool IsScalar(string value, Type type)
    {
        try { Convert.ChangeType(value, type, CultureInfo.InvariantCulture); return true; }
        catch (Exception ex) when (ex is FormatException or OverflowException) { return false; }
    }
}

internal sealed class PlcConnectionEditor : StackPanel
{
    private PlcEditorForm _options = new();
    private readonly ConnectionConfiguration _configuration;

    public PlcConnectionEditor(ConnectionConfiguration configuration, Action<EPLCType> change)
    {
        _configuration = configuration;
        var protocolSelector = new PlcEditorForm();
        protocolSelector.Choice("协议", Enum.GetValues<EPLCType>(), configuration.PlcType, value =>
        {
            change(value);
            Children.Remove(_options);
            BuildOptions();
        });
        Children.Add(protocolSelector);
        BuildOptions();
    }

    public bool IsValid => _options.IsValid;

    private void BuildOptions()
    {
        var form = new PlcEditorForm();
        var connection = _configuration;
        if (connection.IsSerial)
        {
            form.Text("串口", connection.PortName, value => connection.PortName = value);
            form.Integer("波特率", connection.BaudRate, value => connection.BaudRate = value);
            form.Choice("校验位", Enum.GetValues<Parity>(), connection.Parity, value => connection.Parity = value);
            form.Integer("数据位", connection.DataBits, value => connection.DataBits = value);
            form.Choice("停止位", new[] { StopBits.One, StopBits.OnePointFive, StopBits.Two }, connection.StopBits,
                value => connection.StopBits = value);
        }
        else
        {
            var isAds = connection.PlcType == EPLCType.BECKHOFF_ADS;
            form.Text(isAds ? "AMS Net ID" : "PLC IP", connection.RemoteIP, value => connection.RemoteIP = value);
            form.Integer(isAds ? "AMS Port" : "PLC 端口", connection.RemotePort, value => connection.RemotePort = value);
            if (!isAds)
            {
                form.Integer("Ping 次数", connection.PingNum, value => connection.PingNum = value);
                form.Integer("Ping 超时 ms", connection.PingTimeOut, value => connection.PingTimeOut = value);
                if (connection.SupportsLocalBind)
                {
                    form.Check("绑定本地地址", connection.IsBindLocal, value => connection.IsBindLocal = value);
                    form.Text("本地 IP", connection.LocalIP, value => connection.LocalIP = value);
                    form.Integer("本地端口", connection.LocalPort, value => connection.LocalPort = value);
                }
            }
        }
        _options = form;
        Children.Add(form);
    }
}
