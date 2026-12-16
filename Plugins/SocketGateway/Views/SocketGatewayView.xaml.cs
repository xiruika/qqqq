using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Plugins.SocketGateway.Configuration;
using Plugins.SocketGateway.Server;

namespace Plugins.SocketGateway.Views;

public sealed class SocketClientRow
{
    public int Slot { get; init; }
    public string RemoteAddress { get; init; } = "";
    public string ConnectedAtText { get; init; } = "";
    public string LastActivityText { get; init; } = "";
    public long BytesReceived { get; init; }
    public long BytesSent { get; init; }
}

public partial class SocketGatewayView : UserControl
{
    private static readonly Brush RunningBackground = Freeze(new SolidColorBrush(Color.FromRgb(0xEA, 0xF5, 0xEF)));
    private static readonly Brush RunningForeground = Freeze(new SolidColorBrush(Color.FromRgb(0x2D, 0x8A, 0x57)));
    private static readonly Brush StoppedBackground = Freeze(new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xF3)));
    private static readonly Brush StoppedForeground = Freeze(new SolidColorBrush(Color.FromRgb(0x58, 0x6A, 0x7A)));
    private static readonly Brush ErrorForeground = Freeze(new SolidColorBrush(Color.FromRgb(0xB9, 0x1C, 0x1C)));
    private static readonly Brush AccentForeground = Freeze(new SolidColorBrush(Color.FromRgb(0x08, 0x66, 0x5E)));

    private readonly SocketGatewayPlugin _plugin;
    private readonly DispatcherTimer _timer;
    private string _lastClientSignature = "";
    private long _lastLogSequence = -1;
    private bool _busy;

    internal SocketGatewayView(SocketGatewayPlugin plugin)
    {
        _plugin = plugin;
        InitializeComponent();

        ClientGrid.Columns.Add(new DataGridTextColumn { Header = "槽位", Binding = new System.Windows.Data.Binding(nameof(SocketClientRow.Slot)), Width = 48 });
        ClientGrid.Columns.Add(new DataGridTextColumn { Header = "远程地址", Binding = new System.Windows.Data.Binding(nameof(SocketClientRow.RemoteAddress)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        ClientGrid.Columns.Add(new DataGridTextColumn { Header = "连接时间", Binding = new System.Windows.Data.Binding(nameof(SocketClientRow.ConnectedAtText)), Width = 142 });
        ClientGrid.Columns.Add(new DataGridTextColumn { Header = "最近活动", Binding = new System.Windows.Data.Binding(nameof(SocketClientRow.LastActivityText)), Width = 142 });
        ClientGrid.Columns.Add(new DataGridTextColumn { Header = "接收字节", Binding = new System.Windows.Data.Binding(nameof(SocketClientRow.BytesReceived)), Width = 74 });
        ClientGrid.Columns.Add(new DataGridTextColumn { Header = "发送字节", Binding = new System.Windows.Data.Binding(nameof(SocketClientRow.BytesSent)), Width = 74 });

        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _timer.Tick += (_, _) => RefreshView();

        ApplyConfiguration(_plugin.GetConfiguration());
        if (!string.IsNullOrEmpty(_plugin.StartupNotice))
            SetMessage(_plugin.StartupNotice, isError: false);

        Loaded += (_, _) =>
        {
            RefreshView();
            _timer.Start();
        };
        Unloaded += (_, _) => _timer.Stop();
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    private void ApplyConfiguration(SocketGatewayConfiguration configuration)
    {
        txtListenIp.Text = configuration.ListenIp;
        txtListenPort.Text = configuration.ListenPort.ToString(CultureInfo.InvariantCulture);
        txtMaxClients.Text = configuration.MaxClients.ToString(CultureInfo.InvariantCulture);
        chkNeedsInbound.IsChecked = configuration.NeedsInboundCheck;
        txtInboundDevices.Text = string.Join(", ", configuration.NeedsInboundCheckDevices);
    }

    private void RefreshView()
    {
        var status = _plugin.GetServerStatus();

        txtStatus.Text = status.Running ? "运行中" : "已停止";
        StatusBadge.Background = status.Running ? RunningBackground : StoppedBackground;
        txtStatus.Foreground = status.Running ? RunningForeground : StoppedForeground;
        btnToggle.Content = status.Running ? "停止服务器" : "启动服务器";
        txtStatusDetail.Text =
            $"监听 {status.ListenIp}:{status.ListenPort} · 已连接 {status.Clients.Count}/{status.MaxClients}";

        var signature = string.Join("|", status.Clients.Select(client =>
            $"{client.Slot},{client.RemoteAddress},{client.ConnectedAt:O},{client.LastActivity:O},{client.BytesReceived},{client.BytesSent}"));
        if (signature != _lastClientSignature)
        {
            _lastClientSignature = signature;
            ClientGrid.ItemsSource = status.Clients.Select(client => new SocketClientRow
            {
                Slot = client.Slot,
                RemoteAddress = client.RemoteAddress,
                ConnectedAtText = client.ConnectedAt.ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                LastActivityText = client.LastActivity.ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                BytesReceived = client.BytesReceived,
                BytesSent = client.BytesSent
            }).ToList();
        }
        txtNoClients.Visibility = status.Clients.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var logs = _plugin.GetLogs(out var sequence);
        if (sequence != _lastLogSequence)
        {
            _lastLogSequence = sequence;
            EventList.ItemsSource = logs
                .Select(entry => $"[{entry.Time:HH:mm:ss}] [{entry.Source}] {entry.Message}")
                .ToList();
            if (EventList.Items.Count > 0)
                EventList.ScrollIntoView(EventList.Items[^1]);
        }
    }

    private async void BtnToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
            return;

        SetBusy(true);
        try
        {
            if (_plugin.GetServerStatus().Running)
            {
                await _plugin.StopServerAsync();
                SetMessage("外设服务器已停止。", isError: false);
            }
            else
            {
                var configuration = ReadDraftConfiguration();
                await _plugin.StartServerAsync(configuration);
                SetMessage($"外设服务器已启动，监听 {configuration.ListenIp}:{configuration.ListenPort}。", isError: false);
            }
        }
        catch (Exception ex)
        {
            SetMessage(ex.GetBaseException().Message, isError: true);
        }
        finally
        {
            SetBusy(false);
            RefreshView();
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
            return;

        try
        {
            var configuration = ReadDraftConfiguration();
            var status = _plugin.GetServerStatus();
            _plugin.SaveConfiguration(configuration);

            var listenerChanged = status.Running &&
                (configuration.ListenIp != status.ListenIp ||
                 configuration.ListenPort != status.ListenPort ||
                 configuration.MaxClients != status.MaxClients);
            SetMessage(
                listenerChanged
                    ? "配置已保存；监听地址、端口或最大客户端数变更将在重启服务器后生效。"
                    : "外设服务器配置已保存。",
                isError: false);
        }
        catch (Exception ex)
        {
            SetMessage(ex.GetBaseException().Message, isError: true);
        }
    }

    private async void BtnBroadcast_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
            return;

        if (!int.TryParse(txtDeviceId.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var deviceId) ||
            !int.TryParse(txtOrderId.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var orderId))
        {
            SetMessage("设备ID 和命令ID 必须是整数。", isError: true);
            return;
        }

        SetBusy(true);
        try
        {
            var sent = await _plugin.BroadcastCommandAsync(deviceId, orderId);
            SetMessage($"已广播：设备ID={deviceId}，命令ID={orderId}，发送客户端数={sent}。", isError: false);
        }
        catch (Exception ex)
        {
            SetMessage(ex.GetBaseException().Message, isError: true);
        }
        finally
        {
            SetBusy(false);
            RefreshView();
        }
    }

    private SocketGatewayConfiguration ReadDraftConfiguration()
    {
        if (string.IsNullOrWhiteSpace(txtListenIp.Text))
            throw new InvalidDataException("监听地址不能为空。");
        if (!int.TryParse(txtListenPort.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var port))
            throw new InvalidDataException("监听端口必须是整数。");
        if (!int.TryParse(txtMaxClients.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var maxClients))
            throw new InvalidDataException("最大客户端数必须是整数。");

        var devices = new List<int>();
        foreach (var part in txtInboundDevices.Text.Split(
                     [',', '，', ';', '；', ' ', '\t', '\r', '\n'],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var device))
                throw new InvalidDataException($"校验设备ID \"{part}\" 不是有效整数。");
            devices.Add(device);
        }

        var configuration = new SocketGatewayConfiguration
        {
            ListenIp = txtListenIp.Text.Trim(),
            ListenPort = port,
            MaxClients = maxClients,
            NeedsInboundCheck = chkNeedsInbound.IsChecked == true,
            NeedsInboundCheckDevices = devices.Distinct().ToList()
        };
        configuration.Validate();
        return configuration;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        btnToggle.IsEnabled = !busy;
        btnSave.IsEnabled = !busy;
        btnBroadcast.IsEnabled = !busy;
    }

    private void SetMessage(string message, bool isError)
    {
        txtMessage.Text = message;
        txtMessage.Foreground = isError ? ErrorForeground : AccentForeground;
    }
}
