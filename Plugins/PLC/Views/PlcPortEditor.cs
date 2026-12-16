using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Plugins.PLC;

internal sealed class PlcPortEditor : Grid
{
    private readonly PortConfiguration _configuration;
    private readonly ObservableCollection<UnitConfiguration> _units;
    private readonly ListBox _list;
    private readonly StackPanel _details = new();
    private readonly ContentControl _pointEditor = new();
    private readonly PlcEditorForm _summary = new();
    private readonly PlcConnectionEditor _connection;
    private PlcEditorForm? _parameters;
    private PlcEditorForm? _address;
    private readonly TextBlock _status = new() { Margin = new Thickness(0, 7, 0, 7) };

    public PlcPortEditor(PlcPort port, PortConfiguration configuration, Action save)
    {
        _configuration = configuration;
        _units = new ObservableCollection<UnitConfiguration>(configuration.Units);
        _list = new ListBox { ItemsSource = _units, DisplayMemberPath = nameof(UnitConfiguration.Name), MinHeight = 90 };
        _list.SelectionChanged += (_, _) => Select(_list.SelectedItem as UnitConfiguration);

        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(235) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var title = new DockPanel();
        var saveButton = PlcView.Button("保存此端口", save);
        DockPanel.SetDock(saveButton, Dock.Right);
        title.Children.Add(saveButton);
        title.Children.Add(_status);
        SetColumnSpan(title, 2);
        Children.Add(title);

        var toolbar = new WrapPanel();
        var choices = new ComboBox { ItemsSource = UnitCatalog.For(port).ToArray(), MinWidth = 135, SelectedIndex = 0 };
        toolbar.Children.Add(choices);
        toolbar.Children.Add(PlcView.Button("添加", () =>
        {
            if (choices.SelectedItem is UnitDefinition definition)
            {
                var unit = definition.Create();
                _configuration.Units.Add(unit);
                _units.Add(unit);
                _list.SelectedItem = unit;
            }
        }));
        toolbar.Children.Add(PlcView.Button("上移", () => Move(-1)));
        toolbar.Children.Add(PlcView.Button("下移", () => Move(1)));
        toolbar.Children.Add(PlcView.Button("删除", Remove));
        toolbar.Children.Add(PlcView.Button("清空", () =>
        {
            _configuration.Units.Clear();
            _units.Clear();
        }));
        var left = new DockPanel { Margin = new Thickness(0, 0, 12, 0) };
        DockPanel.SetDock(toolbar, Dock.Top);
        left.Children.Add(toolbar);
        left.Children.Add(_list);
        SetRow(left, 1);
        Children.Add(left);

        _summary.Check("启动生产轮询", configuration.PollEnabled, value => configuration.PollEnabled = value);
        _summary.Integer("轮询周期 ms", configuration.CycleTime, value => configuration.CycleTime = value);
        _summary.Check("记录循环统计", configuration.EnableCycleLog, value => configuration.EnableCycleLog = value);
        var pointNotice = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        _connection = new PlcConnectionEditor(configuration.Connection, protocol =>
        {
            _configuration.ChangeProtocol(protocol);
            Select(_list.SelectedItem as UnitConfiguration);
            pointNotice.Text = "当前协议的点位需要重新填写。";
        });

        var connection = new StackPanel();
        connection.Children.Add(_summary);
        connection.Children.Add(_connection);
        connection.Children.Add(pointNotice);
        var right = new StackPanel();
        right.Children.Add(new Expander { Header = "连接设置", Content = connection, Margin = new Thickness(0, 0, 0, 8) });
        right.Children.Add(_details);
        var scroll = new ScrollViewer { Content = right, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        SetColumn(scroll, 1);
        SetRow(scroll, 1);
        Children.Add(scroll);
        _list.SelectedIndex = 0;
    }

    public bool IsValid => _summary.IsValid && _connection.IsValid && (_parameters?.IsValid ?? true) && (_address?.IsValid ?? true);

    public void ShowStatus(PlcPortStatus status)
    {
        var state = status.State switch
        {
            PlcConnectionState.Connected => "已连接",
            PlcConnectionState.Connecting => "连接中",
            PlcConnectionState.Disconnected => "等待重连",
            _ => "已停止"
        };
        _status.Text = $"{state} · 待回写 {status.PendingFeedback} · {_units.Count} 个单元";
    }

    private void Select(UnitConfiguration? unit)
    {
        _details.Children.Clear();
        _parameters = null;
        _address = null;
        _pointEditor.Content = null;
        if (unit == null)
            return;

        var definition = UnitCatalog.Get(unit.Kind);
        var form = new PlcEditorForm();
        form.Text("单元名称", unit.Name, value => unit.Name = value);
        form.Check("启用单元", unit.Enabled, value => unit.Enabled = value);
        foreach (var option in definition.Options)
        {
            var key = option.Key;
            if (option.ValueType == typeof(bool))
                form.Check(option.Label, unit.Flag(key), value => unit.Parameters[key] = value.ToString());
            else if (option.ValueType == typeof(int))
                form.Integer(option.Label, unit.Number(key), value => unit.Parameters[key] = value.ToString(CultureInfo.InvariantCulture));
            else if (option.ValueType.IsEnum)
                form.Choice(option.Label, Enum.GetValues(option.ValueType).Cast<object>(),
                    Enum.ToObject(option.ValueType, unit.Number(key)),
                    value => unit.Parameters[key] = Convert.ToInt32(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
            else
                form.Text(option.Label, unit.Value(key), value => unit.Parameters[key] = value);
        }
        _parameters = form;
        _details.Children.Add(form);

        var fields = new ComboBox
        {
            ItemsSource = definition.PointNames.ToArray(), DisplayMemberPath = "Value",
            Margin = new Thickness(0, 10, 0, 5)
        };
        fields.SelectionChanged += (_, _) =>
        {
            if (fields.SelectedItem is KeyValuePair<string, string> field)
                EditPoint(unit, field.Key);
        };
        _details.Children.Add(fields);
        _details.Children.Add(_pointEditor);
        fields.SelectedIndex = 0;
    }

    private void EditPoint(UnitConfiguration unit, string field)
    {
        if (!unit.Points.TryGetValue(field, out var point))
            unit.Points[field] = point = new PointConfiguration();

        _address = PlcEditorForm.Address(_configuration.Connection.PlcType, point, () => EditPoint(unit, field));
        _pointEditor.Content = _address;
    }

    private void Move(int offset)
    {
        var oldIndex = _list.SelectedIndex;
        var newIndex = oldIndex + offset;
        if (oldIndex < 0 || newIndex < 0 || newIndex >= _units.Count)
            return;

        var unit = _units[oldIndex];
        _configuration.Units.RemoveAt(oldIndex);
        _configuration.Units.Insert(newIndex, unit);
        _units.Move(oldIndex, newIndex);
        _list.SelectedItem = unit;
    }

    private void Remove()
    {
        var index = _list.SelectedIndex;
        if (index < 0)
            return;
        _configuration.Units.RemoveAt(index);
        _units.RemoveAt(index);
        _list.SelectedIndex = Math.Min(index, _units.Count - 1);
    }
}
