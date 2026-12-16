using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Contracts;

namespace DataCollectionSystem.PluginSystem;

/// <summary>
/// 一个插件的“运行时描述对象”。
/// 它保存插件清单信息、当前状态、是否启用、是否提供界面，
/// 以及插件实例和加载上下文等宿主内部对象。
///
/// 界面通常不直接绑定它，而是通过 PluginItemViewModel 间接使用。
/// </summary>
public sealed partial class PluginDescriptor : ObservableObject
{
    /// <summary>插件当前生命周期状态。</summary>
    [ObservableProperty]
    private PluginState _state = PluginState.Discovered;

    /// <summary>用户是否启用该插件。该值会被保存，重启后恢复。</summary>
    [ObservableProperty]
    private bool _isEnabled;

    /// <summary>加载、启动或界面创建失败时的错误信息。</summary>
    [ObservableProperty]
    private string? _error;

    /// <summary>插件是否实现了 IPluginViewProvider。</summary>
    [ObservableProperty]
    private bool _hasView;

    /// <summary>插件界面对象，只在插件启用并选中时创建。</summary>
    [ObservableProperty]
    private FrameworkElement? _view;

    /// <summary>
    /// 根据插件清单创建一个描述对象。
    /// 这时只是“知道有这么一个插件”，还没有加载插件 dll。
    /// </summary>
    internal PluginDescriptor(
        PluginManifest manifest,    // 插件清单信息（Calculator.json）
        string manifestPath,        // 清单文件路径
        string pluginDirectory,     // 插件所在目录，例如 Plugins/Calculator
        string assemblyPath)        // 插件 dll 路径，例如 Plugins/Calculator/Calculator.dll
    {
        Id = manifest.Id;
        Name = manifest.Name;
        Description = manifest.Description;
        Author = manifest.Author;
        Version = manifest.Version;
        EntryType = manifest.EntryType;
        ManifestPath = manifestPath;
        PluginDirectory = pluginDirectory;
        AssemblyPath = assemblyPath;
    }

    /// <summary>插件唯一标识，来自 json 的 id。</summary>
    public string Id { get; }

    /// <summary>插件显示名称。</summary>
    public string Name { get; }

    /// <summary>插件说明，显示在插件列表中。</summary>
    public string Description { get; }

    /// <summary>插件作者。</summary>
    public string Author { get; }

    /// <summary>插件版本。</summary>
    public string Version { get; }

    /// <summary>插件入口类的完整类型名，例如 Plugins.Calculator.CalculatorPlugin。</summary>
    internal string? EntryType { get; }

    /// <summary>插件清单文件路径。</summary>
    public string ManifestPath { get; }

    /// <summary>插件所在目录，例如 Plugins/Calculator。</summary>
    public string PluginDirectory { get; }

    /// <summary>插件 dll 路径，例如 Plugins/Calculator/Calculator.dll。</summary>
    public string AssemblyPath { get; }

    /// <summary>插件实例。未启用时为 null，启用后由 PluginManager 创建。</summary>
    internal IPlugin? Plugin { get; set; }

    /// <summary>插件自己的程序集加载上下文，用于加载和卸载插件 dll。</summary>
    internal PluginLoadContext? LoadContext { get; set; }

    /// <summary>当前插件的消息总线会话，禁用/释放时由宿主统一退订。</summary>
    internal PluginBusSession? BusSession { get; set; }

    /// <summary>传给插件的运行上下文（日志、数据目录、消息总线等）。</summary>
    internal PluginContext? Context { get; set; }

    /// <summary>是否已经调用过 StartAsync，用于决定是否需要 StopAsync。</summary>
    internal bool Started { get; set; }

    /// <summary>是否已经调用过 DisposeAsync，防止重复释放。</summary>
    internal bool Disposed { get; set; }

    /// <summary>
    /// 每个插件自己的“生命周期锁”。
    /// 防止用户连续点击启用/禁用时，同一个插件被同时加载或停止。
    /// </summary>
    internal SemaphoreSlim Gate { get; } = new(1, 1);

    /// <summary>
    /// 获取插件界面。
    /// 第一次调用时创建并缓存界面，之后直接返回同一个对象。
    /// 必须在 UI 线程调用。
    /// </summary>
    public FrameworkElement GetView()
    {
        if (Plugin is not IPluginViewProvider provider)
        {
            throw new InvalidOperationException(
                $"插件“{Name}”没有提供界面。");
        }

        if (View is null)
        {
            var view = provider.CreateView();

            if (view is null)
            {
                throw new InvalidOperationException(
                    $"插件“{Name}”返回了空界面。");
            }

            View = view;
        }

        return View;
    }

    /// <summary>
    /// 释放界面引用。
    /// 禁用插件或关闭宿主时调用，避免 WPF 控件继续占用插件对象。
    /// </summary>
    public void ReleaseView()
    {
        View = null;
    }
}