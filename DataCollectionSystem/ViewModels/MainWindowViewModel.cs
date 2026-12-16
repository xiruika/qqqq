using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using DataCollectionSystem.PluginSystem;

namespace DataCollectionSystem.ViewModels;

/// <summary>
/// 主窗口的 ViewModel。
/// 它负责：
/// 1. 启动时扫描插件；
/// 2. 恢复上次的启用/禁用状态；
/// 3. 提供插件列表、当前选中插件、状态文字和日志；
/// 4. 关闭时释放插件管理器。
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject, IAsyncDisposable
{
    private readonly PluginManager _pluginManager;

    /// <summary>
    /// 当前在左侧列表中选中的插件。
    /// 选中后，右侧会显示它的界面（如果有）。
    /// </summary>
    [ObservableProperty]
    private PluginItemViewModel? _selectedPlugin;

    /// <summary>
    /// 顶部状态文字，例如“已发现 1 个插件，已启用 1 个”。
    /// </summary>
    [ObservableProperty]
    private string _statusText = "正在初始化...";

    /// <summary>
    /// 运行日志。插件和宿主的日志都会追加到这里。
    /// </summary>
    [ObservableProperty]
    private string _logText = string.Empty;

    public MainWindowViewModel(PluginManager pluginManager)
    {
        _pluginManager = pluginManager;
        _pluginManager.LogReceived += OnLogReceived;
    }

    /// <summary>左侧列表的数据源。每一项对应一个插件。</summary>
    public ObservableCollection<PluginItemViewModel> Plugins { get; } = new();

    /// <summary>插件根目录。</summary>
    public string PluginRoot => _pluginManager.PluginRoot;

    /// <summary>显示在顶部的插件目录文字。</summary>
    public string PluginRootText => $"插件目录：{PluginRoot}";

    /// <summary>右侧是否需要显示提示面板（没有插件、未启用、没有界面等）。</summary>
    public bool ShowEmptyPanel => SelectedPlugin is null || SelectedPlugin.ShowPlaceholder;

    /// <summary>提示面板的标题。</summary>
    public string EmptyTitle => SelectedPlugin?.PlaceholderTitle ?? "没有可用插件";

    /// <summary>提示面板的详细说明。</summary>
    public string EmptyHint => SelectedPlugin?.PlaceholderText
        ?? "请将插件放入 Plugins 目录后重启宿主。";

    /// <summary>
    /// 初始化主窗口数据。
    /// 注意：DiscoverAsync 只读取插件清单，不会加载插件 dll；
    /// 真正加载哪些插件，由 RestoreEnabledAsync 根据配置文件决定。
    /// </summary>
    public async Task InitializeAsync()
    {
        // 第一步：扫描 Plugins 目录下的插件清单，建立插件列表。
        await _pluginManager.DiscoverAsync();

        // 把每个 PluginDescriptor 包装成界面使用的 PluginItemViewModel。
        foreach (var descriptor in _pluginManager.Plugins)
        {
            var item = new PluginItemViewModel(_pluginManager, descriptor);
            item.PropertyChanged += OnPluginItemPropertyChanged;
            Plugins.Add(item);
        }

        SelectedPlugin = Plugins.FirstOrDefault();

        // 第二步：读取用户配置，只启动上次被启用的插件。
        await _pluginManager.RestoreEnabledAsync();

        // 如果上次选中的插件已被禁用，优先选中一个已启用的插件。
        if (SelectedPlugin is null || !SelectedPlugin.IsEnabled)
        {
            SelectedPlugin = Plugins.FirstOrDefault(item => item.IsEnabled)
                ?? SelectedPlugin;
        }

        SelectedPlugin?.EnsureView();
        UpdateStatus();
    }

    /// <summary>
    /// 当左侧列表选中项变化时执行。
    /// 只允许一个插件处于 IsActive 状态，并让选中的插件创建界面。
    /// </summary>
    partial void OnSelectedPluginChanged(PluginItemViewModel? value)
    {
        foreach (var item in Plugins)
        {
            item.IsActive = ReferenceEquals(item, value);
        }

        value?.EnsureView();

        OnPropertyChanged(nameof(ShowEmptyPanel));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyHint));
    }

    /// <summary>
    /// 插件项状态变化时刷新状态栏和右侧提示。
    /// </summary>
    private void OnPluginItemPropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, SelectedPlugin))
        {
            OnPropertyChanged(nameof(ShowEmptyPanel));
            OnPropertyChanged(nameof(EmptyTitle));
            OnPropertyChanged(nameof(EmptyHint));
        }

        UpdateStatus();
    }

    /// <summary>
    /// 刷新顶部状态文字。
    /// “已启用”表示用户勾选了插件；“运行中”表示插件当前真的在运行。
    /// </summary>
    private void UpdateStatus()
    {
        var enabled = Plugins.Count(item => item.IsEnabled);
        var running = Plugins.Count(item => item.IsRunning);

        StatusText =
            $"已发现 {Plugins.Count} 个插件，已启用 {enabled} 个，运行中 {running} 个";
    }

    /// <summary>
    /// 接收插件管理器发来的日志。
    /// 插件可能从后台线程写日志，而 WPF 界面只能在 UI 线程更新，
    /// 所以这里用 Dispatcher 切回 UI 线程。
    /// </summary>
    private void OnLogReceived(object? sender, string message)
    {
        var dispatcher = Application.Current?.Dispatcher;

        if (dispatcher is null || dispatcher.CheckAccess())
        {
            AppendLog(message);
            return;
        }

        dispatcher.BeginInvoke(new Action(() => AppendLog(message)));
    }

    /// <summary>
    /// 追加日志。为了避免日志无限增长，超过 20 万字符时只保留最后 10 万字符。
    /// </summary>
    private void AppendLog(string message)
    {
        LogText += message + Environment.NewLine;

        if (LogText.Length > 200_000)
        {
            LogText = LogText[^100_000..];
        }
    }

    /// <summary>
    /// 关闭窗口时释放资源。
    /// 注意：插件管理器在这里只停止/释放插件，不会修改“哪些插件已启用”的配置。
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        _pluginManager.LogReceived -= OnLogReceived;

        foreach (var item in Plugins)
        {
            item.PropertyChanged -= OnPluginItemPropertyChanged;
            item.Dispose();
        }

        Plugins.Clear();

        await _pluginManager.DisposeAsync();
    }
}
