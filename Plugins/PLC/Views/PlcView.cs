using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Plugins.PLC;

internal sealed class PlcView : UserControl
{
    private readonly PlcPlugin _plugin;
    private readonly TabControl _tabs;
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _note = new()
    {
        Text = "配置信息保存后立即生效",
        Foreground = new SolidColorBrush(Color.FromRgb(0x1D, 0x4E, 0xD8)),
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private PlcConfiguration _draft = null!;
    private PlcPortEditor _signal = null!;
    private PlcPortEditor _mes = null!;
    private PlcEditorForm _general = null!;
    private PlcTestEditor _test = null!;
    private ComboBox _portSelector = null!;
    private TextBlock _portStatus = null!;
    private ContentControl _portHost = null!;

    public PlcView(PlcPlugin plugin)
    {
        _plugin = plugin;
        var root = new Grid { Margin = new Thickness(10) };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var footer = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var save = Button("配置参数保存", () => SaveAsync());
        save.Padding = new Thickness(16, 6, 16, 6);
        save.Margin = new Thickness(0, 0, 6, 0);
        footer.Children.Add(save);
        var reload = Button("重载已保存设置", Reload);
        reload.Margin = new Thickness(0, 0, 10, 0);
        Grid.SetColumn(reload, 1);
        footer.Children.Add(reload);
        _message.Margin = new Thickness(0, 0, 10, 0);
        Grid.SetColumn(_message, 2);
        footer.Children.Add(_message);
        Grid.SetColumn(_note, 3);
        footer.Children.Add(_note);
        Grid.SetRow(footer, 1);
        root.Children.Add(footer);

        _tabs = new TabControl();
        root.Children.Add(_tabs);
        Content = root;

        Loaded += (_, _) => { UpdateStatus(); _statusTimer.Start(); };
        Unloaded += (_, _) => { _statusTimer.Stop(); _test.StopRepeat(); };
        _statusTimer.Tick += (_, _) => UpdateStatus();
        Reload();
    }

    internal static Button Button(string caption, Action execute)
    {
        var button = CreateButton(caption);
        button.Click += (_, _) => execute();
        return button;
    }

    internal static Button Button(string caption, Func<Task> execute)
    {
        var button = CreateButton(caption);
        button.Click += async (_, _) => await execute();
        return button;
    }

    private static Button CreateButton(string caption) => new()
    {
        Content = caption, Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 5, 4)
    };

    private void Reload()
    {
        _test?.StopRepeat();
        var selectedTab = Math.Max(0, _tabs.SelectedIndex);
        var selectedPort = _portSelector?.SelectedIndex ?? 0;
        _draft = _plugin.EditConfiguration();
        _signal = new PlcPortEditor(PlcPort.Signal, _draft.Signal);
        _mes = new PlcPortEditor(PlcPort.Mes, _draft.Mes);
        _general = new PlcEditorForm { Margin = new Thickness(8) };
        _general.Text("设备编号", _draft.MachineNo, value => _draft.MachineNo = value);
        _general.Check("保存生产数据 CSV", _draft.IsSaveData, value => _draft.IsSaveData = value);
        _general.Check("启用工艺参数下发", _draft.EnableObtainParam, value => _draft.EnableObtainParam = value);
        _general.Integer("状态上报间隔 秒", _draft.UploadStateTimeSpan, value => _draft.UploadStateTimeSpan = value);
        _general.Integer("寿命上报间隔 秒", _draft.UploadToolUsageTimeSpan, value => _draft.UploadToolUsageTimeSpan = value);
        _test = new PlcTestEditor(_draft, _plugin.Test);

        _portSelector = new ComboBox
        {
            ItemsSource = new[] { "信号读取端口", "MES 流程端口" },
            SelectedIndex = Math.Clamp(selectedPort, 0, 1),
            MinWidth = 180,
            MaxWidth = 240
        };
        _portSelector.SelectionChanged += (_, _) => ShowSelectedPort();
        _portStatus = new TextBlock
        {
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80))
        };
        _portHost = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var portPage = new Grid();
        portPage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        portPage.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var selectorBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        selectorBar.Children.Add(new TextBlock
        {
            Text = "通讯端口选择:",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        });
        selectorBar.Children.Add(_portSelector);
        selectorBar.Children.Add(_portStatus);
        portPage.Children.Add(selectorBar);
        Grid.SetRow(_portHost, 1);
        portPage.Children.Add(_portHost);

        _tabs.Items.Clear();
        AddTab("端口配置", portPage);
        AddTab("运行参数", _general);
        AddTab("通讯测试", _test);
        _tabs.SelectedIndex = Math.Min(selectedTab, _tabs.Items.Count - 1);
        _message.Text = "";
        UpdateStatus();
        ShowSelectedPort();
    }

    private void AddTab(string heading, FrameworkElement content) =>
        _tabs.Items.Add(new TabItem { Header = heading, Content = content, Padding = new Thickness(10, 5, 10, 5) });

    private void ShowSelectedPort()
    {
        if (_signal == null || _mes == null || _portHost == null)
            return;
        var editor = _portSelector.SelectedIndex == 1 ? _mes : _signal;
        _portHost.Content = editor;
        _portStatus.Text = editor.StatusText;
    }

    private void UpdateStatus()
    {
        if (_signal == null || _mes == null)
            return;
        _signal.ShowStatus(_plugin.GetStatus(PlcPort.Signal));
        _mes.ShowStatus(_plugin.GetStatus(PlcPort.Mes));
        if (_portStatus != null)
            _portStatus.Text = (_portSelector.SelectedIndex == 1 ? _mes : _signal).StatusText;
    }

    private async Task SaveAsync()
    {
        if (!IsEnabled)
            return;
        if (!(_signal.IsValid && _mes.IsValid && _general.IsValid && _test.IsValid))
        {
            _message.Text = "请检查标红的配置字段。";
            return;
        }

        IsEnabled = false;
        _message.Text = "正在保存并应用 PLC 配置…";
        try
        {
            await _plugin.SaveAndApplyAsync(_draft);
            _message.Text = "PLC 配置已保存并应用。";
        }
        catch (Exception ex)
        {
            _message.Text = $"保存失败：{ex.GetBaseException().Message}";
        }
        finally
        {
            IsEnabled = true;
        }
    }
}
