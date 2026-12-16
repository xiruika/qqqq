using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using global::PLC;

namespace Plugins.PLC;

internal sealed class PlcTestEditor : Grid
{
    private readonly PlcConfiguration _draft;
    private readonly PlcTestSession _session;
    private readonly PlcConnectionEditor _connection;
    private readonly ContentControl _addressHost = new();
    private readonly StackPanel _controls = new();
    private readonly TextBox _value = new() { MaxLength = 16384, Margin = new Thickness(0, 3, 0, 6) };
    private readonly TextBlock _output = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _stop;
    private PlcEditorForm _address = null!;
    private CancellationTokenSource? _repeat;

    public PlcTestEditor(PlcConfiguration draft, PlcTestSession session)
    {
        _draft = draft;
        _session = session;
        var layout = new StackPanel { Margin = new Thickness(8) };
        _connection = new PlcConnectionEditor(draft.TestConnection, protocol =>
        {
            draft.TestConnection.PlcType = protocol;
            draft.TestPoint = new PointConfiguration();
            PopulatePoint();
        });
        _controls.Children.Add(_connection);

        var connectionButtons = new WrapPanel { Margin = new Thickness(0, 7, 0, 5) };
        connectionButtons.Children.Add(PlcView.Button("连接", () => RunAsync(() => _session.ConnectAsync(_draft.TestConnection))));
        connectionButtons.Children.Add(PlcView.Button("重连", () => RunAsync(() => _session.ReconnectAsync(_draft.TestConnection))));
        connectionButtons.Children.Add(PlcView.Button("断开", () => RunAsync(_session.DisconnectAsync)));
        _controls.Children.Add(connectionButtons);

        _controls.Children.Add(_addressHost);
        PopulatePoint();
        _controls.Children.Add(new Label { Content = "待写值", Target = _value, Padding = new Thickness(0, 7, 0, 0) });
        _controls.Children.Add(_value);
        var ioButtons = new WrapPanel();
        ioButtons.Children.Add(PlcView.Button("读取", () => RunAsync(() => _session.ReadAsync(_draft.TestConnection, _draft.TestPoint))));
        ioButtons.Children.Add(PlcView.Button("写入", () => RunAsync(() => _session.WriteAsync(_draft.TestConnection, _draft.TestPoint, _value.Text))));
        ioButtons.Children.Add(PlcView.Button("生成 1…N", FillSample));
        ioButtons.Children.Add(PlcView.Button("循环写入", RepeatAsync));
        _controls.Children.Add(ioButtons);
        layout.Children.Add(_controls);

        _stop = PlcView.Button("停止循环写入", StopRepeat);
        _stop.IsEnabled = false;
        _stop.HorizontalAlignment = HorizontalAlignment.Left;
        layout.Children.Add(_stop);
        layout.Children.Add(_output);
        Children.Add(new ScrollViewer { Content = layout, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }

    public bool IsValid => _connection.IsValid && _address.IsValid;

    private void PopulatePoint()
    {
        _address = PlcEditorForm.Address(_draft.TestConnection.PlcType, _draft.TestPoint, PopulatePoint);
        _addressHost.Content = _address;
    }

    public void StopRepeat() => _repeat?.Cancel();

    private async Task RunAsync(Func<Task<TestResult>> action)
    {
        if (!IsValid)
        {
            _output.Text = "请检查测试端口的标红字段。";
            return;
        }

        _controls.IsEnabled = false;
        try { Show(await action()); }
        catch (Exception ex) { _output.Text = ex.GetBaseException().Message; }
        finally { _controls.IsEnabled = true; }
    }

    private async Task RepeatAsync()
    {
        if (!IsValid || _repeat != null)
            return;

        using var stop = new CancellationTokenSource();
        _repeat = stop;
        _stop.IsEnabled = true;
        _controls.IsEnabled = false;
        var value = _value.Text;
        using var process = Process.GetCurrentProcess();
        var cpuStart = process.TotalProcessorTime;
        var clock = Stopwatch.StartNew();
        var writes = 0;
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var result = await _session.WriteAsync(_draft.TestConnection, _draft.TestPoint, value);
                var elapsed = clock.Elapsed.TotalSeconds;
                var cpu = (process.TotalProcessorTime - cpuStart).TotalSeconds /
                    Math.Max(elapsed, 0.001) / Environment.ProcessorCount;
                Show(result, $"成功写入 {writes + (result.Success ? 1 : 0)} 次，累计 {elapsed:F1} 秒，进程 CPU {cpu:P1}。\n");
                if (!result.Success)
                    break;
                writes++;
                await Task.Delay(20, stop.Token);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            _output.Text = $"循环写入已停止，成功 {writes} 次，耗时 {clock.Elapsed.TotalSeconds:F1} 秒。";
        }
        catch (Exception ex) { _output.Text = ex.GetBaseException().Message; }
        finally
        {
            _repeat = null;
            _stop.IsEnabled = false;
            _controls.IsEnabled = true;
        }
    }

    private void FillSample()
    {
        try
        {
            if (!IsValid || !_draft.TestPoint.IsConfigured)
                throw new InvalidDataException("请先填写测试点位。");
            var point = _draft.TestPoint.CreateAddress(_draft.TestConnection.PlcType);
            var count = point switch
            {
                AddrInfo_OMRON_EIP eip => PointConfiguration.CountEipLabels(eip),
                AddrInfo_MELSEC_MC mc => mc.AddrLength,
                AddrInfo_OMRON_FINS fins => int.Parse(fins.AddrLength, CultureInfo.InvariantCulture),
                AddrInfo_BECKHOFF_ADS ads => int.Parse(ads.AddrLength, CultureInfo.InvariantCulture),
                AddrInfo_MODBUS_TCP tcp => tcp.AddrLength,
                AddrInfo_MODBUS_RTU rtu => rtu.AddrLength,
                _ => 1
            };
            if (count < 1 || count > 2048)
                throw new InvalidDataException("请手动填写当前批量点位的待写值。");
            _value.Text = string.Join(point.SplitChar, Enumerable.Range(1, count));
        }
        catch (Exception ex) { _output.Text = ex.GetBaseException().Message; }
    }

    private void Show(TestResult result, string prefix = "") =>
        _output.Text = $"{prefix}{(result.Success ? "成功" : "失败")} · {(result.Connected ? "已连接" : "已断开")}\n{result.Details}";
}
