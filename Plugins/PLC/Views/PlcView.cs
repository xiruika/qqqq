using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Plugins.PLC;

internal sealed class PlcView : UserControl
{
    private readonly PlcPlugin _plugin;
    private readonly TabControl _tabs;
    private readonly TextBlock _message = new()
    {
        FontSize = 12,
        Foreground = PlcTheme.Ink2Brush,
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _note = new()
    {
        Text = "配置信息保存后立即生效",
        FontSize = 12,
        FontWeight = FontWeights.SemiBold,
        Foreground = PlcTheme.AccentBrush,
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
        Resources.MergedDictionaries.Add(PlcTheme.Resources);
        Background = PlcTheme.CanvasBrush;
        var root = new Grid { Margin = new Thickness(12) };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var footer = new Grid();
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var save = Button("配置参数保存", () => SaveAsync());
        save.Style = PlcTheme.PrimaryButtonStyle;
        save.Padding = new Thickness(16, 0, 16, 0);
        save.Margin = new Thickness(0, 0, 8, 0);
        footer.Children.Add(save);
        var reload = Button("重载已保存设置", Reload);
        reload.Padding = new Thickness(14, 0, 14, 0);
        reload.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(reload, 1);
        footer.Children.Add(reload);
        _message.Margin = new Thickness(0, 0, 10, 0);
        Grid.SetColumn(_message, 2);
        footer.Children.Add(_message);
        Grid.SetColumn(_note, 3);
        footer.Children.Add(_note);

        var footerCard = PlcTheme.PanelCard();
        footerCard.Padding = new Thickness(12, 8, 12, 8);
        footerCard.Child = footer;
        footerCard.Margin = new Thickness(0, 10, 0, 0);
        Grid.SetRow(footerCard, 1);
        root.Children.Add(footerCard);

        _tabs = new TabControl
        {
            Style = PlcTheme.TabControlStyle,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0)
        };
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
        Content = caption,
        Style = PlcTheme.ButtonStyle,
        Padding = new Thickness(12, 0, 12, 0),
        Margin = new Thickness(0, 0, 6, 0)
    };

    private void Reload()
    {
        _test?.StopRepeat();
        var selectedTab = Math.Max(0, _tabs.SelectedIndex);
        var selectedPort = _portSelector?.SelectedIndex ?? 0;
        _draft = _plugin.EditConfiguration();
        _signal = new PlcPortEditor(PlcPort.Signal, _draft.Signal);
        _mes = new PlcPortEditor(PlcPort.Mes, _draft.Mes);
        _general = new PlcEditorForm { Margin = new Thickness(12) };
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
            MinWidth = 190,
            MaxWidth = 230,
            Style = PlcTheme.ComboBoxStyle
        };
        _portSelector.SelectionChanged += (_, _) => ShowSelectedPort();
        _portStatus = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = PlcTheme.AccentStrongBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        _portHost = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };

        var portPage = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        portPage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        portPage.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var selectorBar = new Grid();
        selectorBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        selectorBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        selectorBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var selectorLabel = new TextBlock
        {
            Text = "通讯端口选择",
            FontSize = 12.5,
            FontWeight = FontWeights.Medium,
            Foreground = PlcTheme.Ink2Brush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0)
        };
        selectorBar.Children.Add(selectorLabel);
        Grid.SetColumn(_portSelector, 1);
        selectorBar.Children.Add(_portSelector);
        var statusBadge = new Border
        {
            Background = PlcTheme.AccentSoftBrush,
            BorderBrush = PlcTheme.AccentLineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 3, 9, 3),
            Margin = new Thickness(12, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new Border
                    {
                        Width = 7,
                        Height = 7,
                        CornerRadius = new CornerRadius(1),
                        Background = PlcTheme.AccentBrush,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 6, 0)
                    },
                    _portStatus
                }
            }
        };
        Grid.SetColumn(statusBadge, 2);
        selectorBar.Children.Add(statusBadge);

        var toolbarCard = PlcTheme.PanelCard();
        toolbarCard.Padding = new Thickness(12, 8, 12, 8);
        toolbarCard.Child = selectorBar;
        portPage.Children.Add(toolbarCard);
        Grid.SetRow(_portHost, 1);
        _portHost.Margin = new Thickness(0, 10, 0, 0);
        portPage.Children.Add(_portHost);

        _tabs.Items.Clear();
        AddTab("端口配置", portPage);
        AddTab("运行参数", _general);
        AddTab("通讯测试", _test);
        _tabs.SelectedIndex = Math.Min(selectedTab, _tabs.Items.Count - 1);
        _message.Text = "";
        _message.Foreground = PlcTheme.Ink2Brush;
        UpdateStatus();
        ShowSelectedPort();
    }

    private void AddTab(string heading, FrameworkElement content) =>
        _tabs.Items.Add(new TabItem { Header = heading, Content = content, Style = PlcTheme.TabItemStyle });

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
            _message.Foreground = PlcTheme.DangerBrush;
            _message.Text = "请检查标红的配置字段。";
            return;
        }

        IsEnabled = false;
        _message.Foreground = PlcTheme.Ink2Brush;
        _message.Text = "正在保存并应用 PLC 配置…";
        try
        {
            await _plugin.SaveAndApplyAsync(_draft);
            _message.Foreground = PlcTheme.AccentBrush;
            _message.Text = "PLC 配置已保存并应用。";
        }
        catch (Exception ex)
        {
            _message.Foreground = PlcTheme.DangerBrush;
            _message.Text = $"保存失败：{ex.GetBaseException().Message}";
        }
        finally
        {
            IsEnabled = true;
        }
    }
}
