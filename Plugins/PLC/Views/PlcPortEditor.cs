using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO.Ports;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using global::PLC;

namespace Plugins.PLC;

internal sealed class PlcPortEditor : Grid
{
    private sealed record AddressTypeOption(int Value, string Name)
    {
        public override string ToString() => $"{Value} - {Name}";
    }

    private static readonly AddressTypeOption[] AddressTypes =
    [
        new(0, "多标签组合"),
        new(1, "单地址"),
        new(2, "数组"),
        new(3, "结构体数组")
    ];

    private static readonly Dictionary<string, string> OptionDescriptions = new()
    {
        ["IsReset"] = "处理完成后是否自动复位触发点位",
        ["FoolProofTime"] = "同一单元两次触发之间的防呆间隔，单位毫秒",
        ["DeviceID"] = "对应外设/设备的编号，-1 表示未绑定",
        ["ScanType"] = "扫码工位类型；同一端口内不可重复",
        ["CodeLength"] = "条码最小长度校验值，-1 表示不校验",
        ["IsSendResult"] = "处理完成后是否把结果回写 PLC",
        ["IsSendQty"] = "是否回写数量/余量",
        ["IsSendUnloadResult"] = "是否回写下料结果",
        ["IsSendRemovalResult"] = "是否回写下机结果",
        ["OrderID"] = "设备命令编号",
        ["DataLength"] = "原始数据长度校验值，-1 或 0 表示不校验",
        ["IsSendData"] = "是否回写数据/条码",
        ["IsDataProcess"] = "是否对回写数据进行重排",
        ["DataProcessMode"] = "数据重排索引配置",
        ["IsSendLimit"] = "是否回写权限",
        ["IsSendUserName"] = "是否回写用户名",
        ["ID_MaxLength"] = "账号最大长度，超出时返回错误",
        ["IsResetUnload"] = "下料处理完成后是否自动复位触发",
        ["IsSendInstallResult"] = "是否回写上机结果",
        ["IsSendCode"] = "是否回写上机条码",
        ["IsResetRemoval"] = "下机处理完成后是否自动复位触发",
        ["CycleTime"] = "心跳信号发送周期，单位毫秒",
        ["DataType"] = "MES 数据类型"
    };

    private static readonly Dictionary<string, string> FieldLabels = new()
    {
        ["StorageType"] = "存储类型",
        ["DataType"] = "数据类型",
        ["AddressType"] = "地址类型",
        ["LabelIndex"] = "标签索引",
        ["LabelLength"] = "标签长度",
        ["StructArrIndex"] = "结构数组索引",
        ["StructArrLength"] = "结构数组长度",
        ["DataFormat"] = "数据格式",
        ["AccessMode"] = "访问模式",
        ["AddrLength"] = "地址长度",
        ["DevID"] = "设备编号",
        ["EndChar"] = "结束字符",
        ["StorageArea"] = "存储区",
        ["AddressBit"] = "地址位"
    };

    private static readonly Dictionary<string, string> FieldDescriptions = new()
    {
        ["StorageType"] = "EIP 存储类型：VALUE 数值 / CHAR 字符串",
        ["DataType"] = "PLC 点位的数据类型",
        ["AddressType"] = "地址类型：0-多标签组合（标签间用分号 ; 分隔）；1-单地址；2-数组（标签填数组名，按标签索引/长度展开）；3-结构体数组（标签填 结构体名.成员名，按结构体数组索引/长度与标签索引/长度展开）",
        ["LabelIndex"] = "标签索引：数组起始下标（地址类型 2、3 时有效）",
        ["LabelLength"] = "标签长度：数组元素数量（地址类型 2、3 时有效）",
        ["StructArrIndex"] = "结构体数组索引：结构体起始下标（地址类型 3 时有效）",
        ["StructArrLength"] = "结构体数组长度：结构体数量（地址类型 3 时有效）",
        ["DataFormat"] = "Modbus 数据字节序/格式",
        ["AccessMode"] = "读写访问模式",
        ["AddrLength"] = "批量地址长度",
        ["DevID"] = "Modbus 从站设备编号",
        ["EndChar"] = "地址结束字符",
        ["StorageArea"] = "FINS 存储区",
        ["AddressBit"] = "FINS 位地址"
    };

    private readonly PortConfiguration _configuration;
    private readonly ObservableCollection<UnitConfiguration> _units;
    private readonly ListBox _unitList;
    private readonly ListBox _availableList;
    private readonly ContentControl _unitHost = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly ScrollViewer _portScroll = new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
    };
    private readonly TextBlock _portMeta = MetaText();
    private readonly TextBlock _unitCount = CountText();
    private readonly TextBlock _unitPanelTitle = new()
    {
        FontSize = 13.5,
        FontWeight = FontWeights.Bold,
        Foreground = PlcTheme.InkBrush,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
        MaxWidth = 150
    };
    private readonly TextBlock _unitPosition = MetaText();
    private readonly TextBlock _portDescTitle = new()
    {
        FontSize = 12,
        FontWeight = FontWeights.SemiBold,
        Foreground = PlcTheme.InkBrush,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _portDescBody = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 5, 0, 0),
        FontSize = 11.5,
        Foreground = PlcTheme.Ink2Brush
    };
    private readonly TextBlock _unitDescTitle = new()
    {
        FontSize = 12,
        FontWeight = FontWeights.SemiBold,
        Foreground = PlcTheme.InkBrush,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _unitDescBody = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 5, 0, 0),
        FontSize = 11.5,
        Foreground = PlcTheme.Ink2Brush
    };
    private PlcPropertyGrid _portGrid = null!;
    private PlcPropertyGrid? _unitGrid;
    private UnitConfiguration? _headerUnit;
    private string _statusText = "";

    public PlcPortEditor(PlcPort port, PortConfiguration configuration)
    {
        _configuration = configuration;
        _units = new ObservableCollection<UnitConfiguration>(configuration.Units);
        _unitCount.Text = _units.Count.ToString(CultureInfo.InvariantCulture);
        _unitList = CreateListBox(nameof(UnitConfiguration.Name), _units);
        _unitList.SelectionChanged += (_, _) => ShowUnit(_unitList.SelectedItem as UnitConfiguration);

        var definitions = UnitCatalog.For(port).ToArray();
        _availableList = CreateListBox(nameof(UnitDefinition.Name), definitions);
        _availableList.MouseDoubleClick += (_, _) => AddSelected();
        _units.CollectionChanged += (_, _) =>
        {
            _unitCount.Text = _units.Count.ToString(CultureInfo.InvariantCulture);
            UpdateUnitHeader(_unitList.SelectedItem as UnitConfiguration);
        };

        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });

        var left = new Grid { Margin = new Thickness(0, 0, 10, 0) };
        left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var leftCard = PlcTheme.PanelCard();
        var leftContent = new Grid();
        leftContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        leftContent.Children.Add(PanelHeader(HeaderTitle("端口参数"), _portMeta));
        Grid.SetRow(_portScroll, 1);
        leftContent.Children.Add(_portScroll);
        leftCard.Child = leftContent;
        left.Children.Add(leftCard);
        var portDescription = DescriptionBox(_portDescTitle, _portDescBody);
        portDescription.Margin = new Thickness(0, 8, 0, 0);
        Grid.SetRow(portDescription, 1);
        left.Children.Add(portDescription);
        Children.Add(left);

        var middle = new Grid { Margin = new Thickness(0, 0, 10, 0) };
        middle.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        middle.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var unitArea = ListWithButtons(_unitList,
            IconButton("M 8,12.5 L 8,3.5 M 4,7.5 L 8,3.5 L 12,7.5", "上移", () => Move(-1)),
            IconButton("M 8,3.5 L 8,12.5 M 4,8.5 L 8,12.5 L 12,8.5", "下移", () => Move(1)),
            IconButton("M 3.5,3.5 L 12.5,12.5 M 12.5,3.5 L 3.5,12.5", "删除所选模块", RemoveSelected),
            IconButton("M 3,4.5 L 13,4.5 M 6.3,4.5 L 6.3,2.9 L 9.7,2.9 L 9.7,4.5 M 4.3,4.5 L 4.8,12.8 L 11.2,12.8 L 11.7,4.5 M 6.8,7 L 6.8,10.5 M 9.2,7 L 9.2,10.5", "清空当前列表", ClearUnits));
        var unitCard = PanelWithBody(HeaderTitle("当前通讯端口执行列表"), CountChip(_unitCount), unitArea);
        middle.Children.Add(unitCard);

        var availableCount = CountText(definitions.Length.ToString(CultureInfo.InvariantCulture));
        var availableArea = ListWithButtons(_availableList,
            IconButton("M 8,3.2 L 8,12.8 M 3.2,8 L 12.8,8", "添加所选模块", AddSelected));
        var availableCard = PanelWithBody(HeaderTitle("可用的通讯模块列表"), CountChip(availableCount), availableArea);
        availableCard.Margin = new Thickness(0, 10, 0, 0);
        Grid.SetRow(availableCard, 1);
        middle.Children.Add(availableCard);
        Grid.SetColumn(middle, 1);
        Children.Add(middle);

        var right = new Grid();
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var rightCard = PlcTheme.PanelCard();
        var rightContent = new Grid();
        rightContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rightContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var unitTitle = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock
                {
                    Text = "模块设置",
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = PlcTheme.AccentBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 7, 0)
                },
                _unitPanelTitle
            }
        };
        rightContent.Children.Add(PanelHeader(unitTitle, _unitPosition));
        var unitScroll = new ScrollViewer
        {
            Content = _unitHost,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Grid.SetRow(unitScroll, 1);
        rightContent.Children.Add(unitScroll);
        rightCard.Child = rightContent;
        right.Children.Add(rightCard);
        var unitDescription = DescriptionBox(_unitDescTitle, _unitDescBody);
        unitDescription.Margin = new Thickness(0, 8, 0, 0);
        Grid.SetRow(unitDescription, 1);
        right.Children.Add(unitDescription);
        Grid.SetColumn(right, 2);
        Children.Add(right);

        BuildPortGrid();
        if (_units.Count > 0)
            _unitList.SelectedIndex = 0;
        else
            ShowUnit(null);
    }

    public bool IsValid => _portGrid.IsValid && (_unitGrid?.IsValid ?? true);

    public string StatusText => _statusText;

    public void ShowStatus(PlcPortStatus status)
    {
        var state = status.State switch
        {
            PlcConnectionState.Connected => "已连接",
            PlcConnectionState.Connecting => "连接中",
            PlcConnectionState.Disconnected => "等待重连",
            _ => "已停止"
        };
        _statusText = $"{state} · 待回写 {status.PendingFeedback} · {_units.Count} 个单元";
    }

    private void BuildPortGrid()
    {
        var connection = _configuration.Connection;
        var grid = new PlcPropertyGrid(DescribePort) { LabelWidth = 122 };

        if (connection.IsSerial)
        {
            BuildProtocolGroup(grid);
            grid.Group("串口设置");
            grid.Text("串口", connection.PortName, value => connection.PortName = value,
                description: "串口名称，例如 COM1");
            grid.Integer("波特率", connection.BaudRate, value => connection.BaudRate = value,
                "串口通讯速率", value => value > 0);
            grid.Choice("校验位", Enum.GetValues<Parity>(), connection.Parity, value => connection.Parity = value,
                "串口校验方式");
            grid.Integer("数据位", connection.DataBits, value => connection.DataBits = value,
                "串口数据位数（5–8）", value => value is >= 5 and <= 8);
            grid.Choice("停止位", new[] { StopBits.One, StopBits.OnePointFive, StopBits.Two }, connection.StopBits,
                value => connection.StopBits = value, "串口停止位");
        }
        else
        {
            if (connection.SupportsLocalBind)
            {
                grid.Group("本地地址");
                grid.Text("本地IP地址", connection.LocalIP, value => connection.LocalIP = value,
                    description: "绑定本地时使用的 IPv4 地址");
                grid.Integer("本地端口号", connection.LocalPort, value => connection.LocalPort = value,
                    "绑定本地时使用的端口号", value => value is >= 0 and <= 65535);
                grid.Check("是否绑定本地", connection.IsBindLocal, value => connection.IsBindLocal = value,
                    "是否使用指定本地 IP 和端口连接 PLC");
            }
            BuildProtocolGroup(grid);
            var isAds = connection.PlcType == EPLCType.BECKHOFF_ADS;
            if (!isAds)
            {
                grid.Group("网络诊断");
                grid.Integer("PING网络次数", connection.PingNum, value => connection.PingNum = value,
                    "建立连接前进行 PING 探测的次数", value => value > 0);
                grid.Integer("PING超时时间", connection.PingTimeOut, value => connection.PingTimeOut = value,
                    "单次 PING 探测的超时时间，单位毫秒", value => value > 0);
            }
            grid.Group("远程地址");
            grid.Text(isAds ? "AMS Net ID" : "远程IP地址", connection.RemoteIP, value => connection.RemoteIP = value,
                description: isAds ? "Beckhoff ADS 的 AMS Net ID，六段十进制地址" : "PLC 的 IPv4 地址");
            grid.Integer(isAds ? "AMS Port" : "远程端口号", connection.RemotePort, value => connection.RemotePort = value,
                isAds ? "Beckhoff ADS 的 AMS 端口号" : "PLC 的通讯端口号", value => value is >= 1 and <= 65535);
        }

        grid.Group("轮询设置");
        grid.Check("启动生产轮询", _configuration.PollEnabled, value => _configuration.PollEnabled = value,
            "是否启用该端口的后台生产轮询");
        grid.Integer("轮询周期 ms", _configuration.CycleTime, value => _configuration.CycleTime = value,
            "该端口生产轮询的周期，单位毫秒", value => value > 0);
        grid.Check("记录循环统计", _configuration.EnableCycleLog, value => _configuration.EnableCycleLog = value,
            "是否记录每个轮询周期的耗时统计");

        _portGrid = grid;
        _portMeta.Text = $"{grid.GroupCount} 组参数";
        _portScroll.Content = grid;
        DescribePort("通讯协议类型", "设备进行通讯所使用的协议类型");
    }

    private void BuildProtocolGroup(PlcPropertyGrid grid)
    {
        grid.Group("通讯协议");
        grid.Choice("通讯协议类型", Enum.GetValues<EPLCType>(), _configuration.Connection.PlcType, value =>
        {
            _configuration.ChangeProtocol(value);
            BuildPortGrid();
            ShowUnit(_unitList.SelectedItem as UnitConfiguration);
        }, "设备进行通讯所使用的协议类型");
    }

    private void ShowUnit(UnitConfiguration? unit, string? expandField = null)
    {
        _unitGrid = null;
        SetHeaderUnit(unit);
        if (unit == null)
        {
            _unitHost.Content = new TextBlock
            {
                Text = "请在当前通讯端口执行列表中选择或添加通讯模块。",
                Foreground = PlcTheme.Ink3Brush,
                FontSize = 12.5,
                Margin = new Thickness(14),
                TextWrapping = TextWrapping.Wrap
            };
            DescribeUnit("通讯模块", "选择列表中的通讯模块后，可在这里编辑模块参数和地址。");
            return;
        }

        var definition = UnitCatalog.Get(unit.Kind);
        var grid = new PlcPropertyGrid(DescribeUnit) { LabelWidth = 126 };
        if (definition.Options.Length > 0)
        {
            grid.Group("操作设置");
            foreach (var option in definition.Options)
            {
                var key = option.Key;
                var description = OptionDescriptions.TryGetValue(key, out var text) ? text : option.Label;
                if (option.ValueType == typeof(bool))
                {
                    grid.Check(option.Label, unit.Flag(key), value => unit.Parameters[key] = value.ToString(),
                        description);
                }
                else if (option.ValueType == typeof(int))
                {
                    grid.Integer(option.Label, unit.Number(key),
                        value => unit.Parameters[key] = value.ToString(CultureInfo.InvariantCulture), description);
                }
                else if (option.ValueType.IsEnum)
                {
                    grid.Choice(option.Label, Enum.GetValues(option.ValueType).Cast<object>(),
                        Enum.ToObject(option.ValueType, unit.Number(key)),
                        value => unit.Parameters[key] = Convert.ToInt32(value, CultureInfo.InvariantCulture)
                            .ToString(CultureInfo.InvariantCulture),
                        description);
                }
                else
                {
                    grid.Text(option.Label, unit.Value(key), value => unit.Parameters[key] = value,
                        description: description);
                }
            }
        }

        grid.Group("地址设置");
        var protocol = _configuration.Connection.PlcType;
        var firstPoint = true;
        foreach (var (field, label) in definition.PointNames)
        {
            if (!unit.Points.TryGetValue(field, out var point))
                unit.Points[field] = point = new PointConfiguration();

            var pointLabel = $"{label}地址";
            var expanded = expandField == null ? firstPoint : field == expandField;
            firstPoint = false;
            grid.BeginNode(pointLabel, point.AddrLabel, value => point.AddrLabel = value,
                $"PLC 读写的{label}点位地址", expanded);
            grid.Text("分割字符", point.SplitChar.ToString(), value => point.SplitChar = value[0],
                value => value.Length == 1, "多个数据值之间的分隔字符");

            var address = point.CreateAddress(protocol, includeLabel: false);
            foreach (var property in PointConfiguration.GetFields(address))
            {
                var key = property.Name;
                var type = property.PropertyType;
                var initial = property.GetValue(address);
                var fieldLabel = FieldLabels.TryGetValue(key, out var labelText) ? labelText : key;
                var fieldDescription = FieldDescriptions.TryGetValue(key, out var description) ? description : key;
                if (type.IsEnum)
                {
                    grid.Choice(fieldLabel, Enum.GetValues(type).Cast<object>(), initial!, value =>
                    {
                        point.Fields[key] = value.ToString()!;
                        if (key == "DataType" && protocol is EPLCType.MODBUS_RTU or EPLCType.MODBUS_ASCII or EPLCType.MODBUS_TCP)
                        {
                            point.Fields.Remove("DataFormat");
                            ShowUnit(unit, field);
                        }
                    }, fieldDescription);
                }
                else if (key == "AddressType" && protocol == EPLCType.OMRON_EIP)
                {
                    var addressType = (int)initial!;
                    var options = AddressTypes.ToList();
                    if (options.All(option => option.Value != addressType))
                        options.Add(new AddressTypeOption(addressType, "自定义"));
                    grid.Choice(fieldLabel, options, options.First(option => option.Value == addressType),
                        option => point.Fields[key] = option.Value.ToString(CultureInfo.InvariantCulture), fieldDescription);
                }
                else
                {
                    grid.Text(fieldLabel, Convert.ToString(initial, CultureInfo.InvariantCulture) ?? "",
                        value => point.Fields[key] = value, type == typeof(string) ? null : value => PlcEditorForm.IsScalar(value, type),
                        fieldDescription);
                }
            }
            grid.EndNode();
        }

        grid.Group("通用设置");
        grid.Check("模块使能开关", unit.Enabled, value => unit.Enabled = value, "是否启用当前通讯模块");
        grid.Text("通讯模块名称", unit.Name, value => unit.Name = value,
            value => !string.IsNullOrWhiteSpace(value), "当前通讯模块的显示名称");

        _unitGrid = grid;
        _unitHost.Content = grid;
        var defaultPoint = definition.PointNames.FirstOrDefault();
        DescribeUnit(defaultPoint.Key == null ? "模块使能开关" : $"{defaultPoint.Value}地址",
            defaultPoint.Key == null ? "是否启用当前通讯模块" : $"PLC 读写的{defaultPoint.Value}点位地址");
    }

    private void SetHeaderUnit(UnitConfiguration? unit)
    {
        if (_headerUnit != null)
            _headerUnit.PropertyChanged -= OnHeaderUnitChanged;
        _headerUnit = unit;
        if (unit != null)
            unit.PropertyChanged += OnHeaderUnitChanged;
        UpdateUnitHeader(unit);
    }

    private void OnHeaderUnitChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UnitConfiguration.Name) && sender is UnitConfiguration unit)
            UpdateUnitHeader(unit);
    }

    private void UpdateUnitHeader(UnitConfiguration? unit)
    {
        if (unit == null)
        {
            _unitPanelTitle.Text = "未选中";
            _unitPosition.Text = "";
            return;
        }
        _unitPanelTitle.Text = unit.Name;
        var index = _units.IndexOf(unit);
        _unitPosition.Text = index >= 0 ? $"第 {index + 1} / {_units.Count} 项" : $"{_units.Count} 个单元";
    }

    private void AddSelected()
    {
        if (_availableList.SelectedItem is not UnitDefinition definition)
            return;
        var unit = definition.Create();
        _configuration.Units.Add(unit);
        _units.Add(unit);
        _unitList.SelectedItem = unit;
        _unitList.ScrollIntoView(unit);
    }

    private void RemoveSelected()
    {
        var index = _unitList.SelectedIndex;
        if (index < 0)
            return;
        _configuration.Units.RemoveAt(index);
        _units.RemoveAt(index);
        _unitList.SelectedIndex = Math.Min(index, _units.Count - 1);
    }

    private void ClearUnits()
    {
        _configuration.Units.Clear();
        _units.Clear();
    }

    private void Move(int offset)
    {
        var oldIndex = _unitList.SelectedIndex;
        var newIndex = oldIndex + offset;
        if (oldIndex < 0 || newIndex < 0 || newIndex >= _units.Count)
            return;

        var unit = _units[oldIndex];
        _configuration.Units.RemoveAt(oldIndex);
        _configuration.Units.Insert(newIndex, unit);
        _units.Move(oldIndex, newIndex);
        _unitList.SelectedItem = unit;
        _unitList.ScrollIntoView(unit);
        UpdateUnitHeader(unit);
    }

    private void DescribePort(string title, string body)
    {
        _portDescTitle.Text = title;
        _portDescBody.Text = body;
    }

    private void DescribeUnit(string title, string body)
    {
        _unitDescTitle.Text = title;
        _unitDescBody.Text = body;
    }

    private static ListBox CreateListBox(string displayMember, System.Collections.IEnumerable source)
    {
        var list = new ListBox
        {
            ItemsSource = source,
            DisplayMemberPath = displayMember,
            Background = PlcTheme.PanelBrush,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            ItemContainerStyle = PlcTheme.ListBoxItemStyle
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        return list;
    }

    private static Border PanelWithBody(FrameworkElement title, FrameworkElement meta, FrameworkElement body)
    {
        var card = PlcTheme.PanelCard();
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.Children.Add(PanelHeader(title, meta));
        Grid.SetRow(body, 1);
        layout.Children.Add(body);
        card.Child = layout;
        return card;
    }

    private static Border PanelHeader(FrameworkElement title, FrameworkElement? right = null)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(title);
        if (right != null)
        {
            Grid.SetColumn(right, 1);
            right.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(right);
        }
        return new Border
        {
            Background = PlcTheme.PanelHeadBrush,
            BorderBrush = PlcTheme.LineBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            CornerRadius = new CornerRadius(5, 5, 0, 0),
            Padding = new Thickness(12, 7, 10, 7),
            Child = grid
        };
    }

    private static TextBlock HeaderTitle(string text) => new()
    {
        Text = text,
        FontSize = 13.5,
        FontWeight = FontWeights.Bold,
        Foreground = PlcTheme.InkBrush,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static TextBlock MetaText(string text = "") => new()
    {
        Text = text,
        FontSize = 11.5,
        Foreground = PlcTheme.Ink3Brush,
        VerticalAlignment = VerticalAlignment.Center,
        FontFamily = PlcTheme.UiFont
    };

    private static TextBlock CountText(string text = "") => new()
    {
        Text = text,
        MinWidth = 18,
        TextAlignment = TextAlignment.Center,
        FontFamily = PlcTheme.NumberFont,
        FontSize = 11,
        FontWeight = FontWeights.SemiBold,
        Foreground = PlcTheme.Ink2Brush,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Border CountChip(TextBlock value) => new()
    {
        Background = PlcTheme.PanelSubtleBrush,
        BorderBrush = PlcTheme.LineBrush,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10),
        Padding = new Thickness(7, 1, 7, 1),
        Child = value
    };

    private static Border DescriptionBox(TextBlock title, TextBlock body)
    {
        var badge = new Border
        {
            Background = PlcTheme.AccentSoftBrush,
            BorderBrush = PlcTheme.AccentLineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(5, 1, 5, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "说明",
                FontFamily = PlcTheme.UiFont,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = PlcTheme.AccentBrush
            }
        };
        var head = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { badge, title }
        };
        title.Margin = new Thickness(7, 0, 0, 0);
        return new Border
        {
            MinHeight = 76,
            MaxHeight = 150,
            Background = PlcTheme.PanelSubtleBrush,
            BorderBrush = PlcTheme.LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(9, 7, 9, 7),
            Child = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = new StackPanel { Children = { head, body } }
            }
        };
    }

    private static Grid ListWithButtons(ListBox list, params Button[] buttons)
    {
        var area = new Grid();
        area.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        area.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        area.Children.Add(list);
        var panel = new StackPanel { Margin = new Thickness(8, 8, 8, 8), VerticalAlignment = VerticalAlignment.Top };
        for (var index = 0; index < buttons.Length; index++)
        {
            if (index == buttons.Length - 1)
                buttons[index].Margin = new Thickness(0);
            panel.Children.Add(buttons[index]);
        }
        Grid.SetColumn(panel, 1);
        area.Children.Add(panel);
        return area;
    }

    private static Button IconButton(string pathData, string tooltip, Action action)
    {
        var path = new Path
        {
            Data = Geometry.Parse(pathData),
            Stroke = PlcTheme.Ink2Brush,
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 16,
            Height = 16,
            Stretch = Stretch.Uniform
        };
        var button = new Button
        {
            Content = path,
            Style = PlcTheme.ButtonStyle,
            Width = 30,
            Height = 28,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 0, 6),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = tooltip
        };
        AutomationProperties.SetName(button, tooltip);
        button.Click += (_, _) => action();
        return button;
    }
}
