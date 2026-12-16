using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Plugins.PLC;

internal sealed class PlcView : UserControl
{
    private readonly PlcPlugin _plugin;
    private readonly TabControl _tabs = new();
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 2) };
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private PlcConfiguration _draft = null!;
    private PlcPortEditor _signal = null!;
    private PlcPortEditor _mes = null!;
    private PlcEditorForm _general = null!;
    private PlcTestEditor _test = null!;

    public PlcView(PlcPlugin plugin)
    {
        _plugin = plugin;
        var layout = new DockPanel { Margin = new Thickness(12) };
        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 5) };
        toolbar.Children.Add(Button("保存并应用", () => SaveAsync()));
        toolbar.Children.Add(Button("重载已保存设置", Reload));
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel.SetDock(_message, Dock.Bottom);
        layout.Children.Add(toolbar);
        layout.Children.Add(_message);
        layout.Children.Add(_tabs);
        Content = layout;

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
        var selected = Math.Max(0, _tabs.SelectedIndex);
        _draft = _plugin.EditConfiguration();
        _signal = new PlcPortEditor(PlcPort.Signal, _draft.Signal, () => _ = SaveAsync(PlcPort.Signal));
        _mes = new PlcPortEditor(PlcPort.Mes, _draft.Mes, () => _ = SaveAsync(PlcPort.Mes));
        _general = new PlcEditorForm { Margin = new Thickness(8) };
        _general.Text("设备编号", _draft.MachineNo, value => _draft.MachineNo = value);
        _general.Check("保存生产数据 CSV", _draft.IsSaveData, value => _draft.IsSaveData = value);
        _general.Check("启用工艺参数下发", _draft.EnableObtainParam, value => _draft.EnableObtainParam = value);
        _general.Integer("状态上报间隔 秒", _draft.UploadStateTimeSpan, value => _draft.UploadStateTimeSpan = value);
        _general.Integer("寿命上报间隔 秒", _draft.UploadToolUsageTimeSpan, value => _draft.UploadToolUsageTimeSpan = value);
        _test = new PlcTestEditor(_draft, _plugin.Test);

        _tabs.Items.Clear();
        AddTab("信号读取", _signal);
        AddTab("MES 流程", _mes);
        AddTab("运行参数", _general);
        AddTab("通讯测试", _test);
        _tabs.SelectedIndex = selected;
        _message.Text = "";
        UpdateStatus();
    }

    private void AddTab(string heading, FrameworkElement content) =>
        _tabs.Items.Add(new TabItem { Header = heading, Content = content, Padding = new Thickness(10, 5, 10, 5) });

    private void UpdateStatus()
    {
        _signal.ShowStatus(_plugin.GetStatus(PlcPort.Signal));
        _mes.ShowStatus(_plugin.GetStatus(PlcPort.Mes));
    }

    private async Task SaveAsync(PlcPort? port = null)
    {
        if (!IsEnabled)
            return;
        var valid = port switch
        {
            PlcPort.Signal => _signal.IsValid,
            PlcPort.Mes => _mes.IsValid,
            _ => _signal.IsValid && _mes.IsValid && _general.IsValid && _test.IsValid
        };

        if (!valid)
        {
            _message.Text = "请检查标红的配置字段。";
            return;
        }

        var candidate = _draft;
        if (port != null)
        {
            candidate = _plugin.EditConfiguration();
            if (port == PlcPort.Signal) candidate.Signal = _draft.Signal;
            else candidate.Mes = _draft.Mes;
        }

        IsEnabled = false;
        _message.Text = "正在保存并应用 PLC 配置…";
        try
        {
            await _plugin.SaveAndApplyAsync(candidate);
            _message.Text = port == null ? "PLC 配置已保存并应用。" : $"{port} 端口已保存并应用。";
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
