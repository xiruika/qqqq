using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Contracts;
using DataCollectionSystem.PluginSystem;
using System.ComponentModel;
using System.Windows;

namespace DataCollectionSystem.ViewModels;

/// <summary>
/// 左侧插件列表中的一行。
/// 它把底层的 PluginDescriptor 转换成界面能直接绑定的属性，
/// 并负责把“启用/禁用”按钮转成对 PluginManager 的调用。
/// </summary>
public sealed partial class PluginItemViewModel : ObservableObject, IDisposable
{
    private readonly PluginManager _pluginManager;
    private readonly PluginDescriptor _descriptor;

    /// <summary>
    /// 当前是否在右侧显示该插件。
    /// 一个插件可以“已启用但未显示”，所以这个状态和 IsEnabled 分开。
    /// </summary>
    [ObservableProperty]
    private bool _isActive;

    public PluginItemViewModel(
        PluginManager pluginManager,
        PluginDescriptor descriptor)
    {
        _pluginManager = pluginManager;
        _descriptor = descriptor;
        _descriptor.PropertyChanged += OnDescriptorPropertyChanged;
    }

    /// <summary>插件唯一 ID，用来保存启用状态。</summary>
    public string Id => _descriptor.Id;

    /// <summary>插件显示名称。</summary>
    public string Name => _descriptor.Name;

    /// <summary>插件说明。</summary>
    public string Description => _descriptor.Description;

    /// <summary>插件作者。</summary>
    public string Author => _descriptor.Author;

    /// <summary>插件版本。</summary>
    public string Version => _descriptor.Version;

    /// <summary>列表中显示的“作者 · 版本”文字。</summary>
    public string AuthorVersionText => $"{Author} · v{Version}";

    /// <summary>用户是否勾选了“启用”，该状态会被保存到配置文件。</summary>
    public bool IsEnabled => _descriptor.IsEnabled;

    /// <summary>插件当前是否处于 Running 状态。</summary>
    public bool IsRunning => _descriptor.State == PluginState.Running;

    /// <summary>插件是否实现了 IPluginViewProvider，也就是是否有界面。</summary>
    public bool HasView => _descriptor.HasView;

    /// <summary>插件界面对象；未启用或没有界面时为 null。</summary>
    public FrameworkElement? View => _descriptor.View;

    /// <summary>插件加载或界面创建失败时的错误信息。</summary>
    public string? Error => _descriptor.Error;

    /// <summary>右侧是否显示“插件未启用/没有界面”等提示。</summary>
    public bool ShowPlaceholder => View is null;

    /// <summary>把内部状态转换成中文文字，供界面显示。</summary>
    public string StateText => _descriptor.State switch
    {
        PluginState.Discovered => "已发现",
        PluginState.Disabled => "已禁用",
        PluginState.Loading => "加载中",
        PluginState.Loaded => "已加载",
        PluginState.Starting => "启动中",
        PluginState.Running => IsActive ? "使用中" : "运行中",
        PluginState.Stopping => "停止中",
        PluginState.Stopped => "已停止",
        PluginState.Unloading => "卸载中",
        PluginState.Unloaded => "已卸载",
        PluginState.Faulted => "异常",
        PluginState.Invalid => "无效",
        _ => _descriptor.State.ToString()
    };

    public string PlaceholderTitle => Error is not null
        ? "插件异常"
        : !IsEnabled
            ? "插件未启用"
            : !HasView
                ? "该插件没有界面"
                : "正在准备界面";

    public string PlaceholderText => Error
        ?? (!IsEnabled
            ? "勾选左侧“启用”后加载插件。"
            : !HasView
                ? "该插件在后台运行，没有提供界面。"
                : "请在左侧选择插件。");

    /// <summary>
    /// 选中/取消选中时由 MainWindowViewModel 调用。
    /// 选中且插件已启用时，才去创建界面。
    /// </summary>
    partial void OnIsActiveChanged(bool value)
    {
        OnPropertyChanged(nameof(StateText));

        if (value)
        {
            EnsureView();
        }
    }

    /// <summary>
    /// 确保插件界面已经创建。
    /// 没有启用、没有界面或已经创建过时直接返回。
    /// </summary>
    public void EnsureView()
    {
        if (!IsActive || !IsEnabled || !HasView || View is not null)
        {
            return;
        }

        try
        {
            _descriptor.GetView();
        }
        catch (Exception ex)
        {
            _descriptor.Error = $"创建界面失败：{ex.Message}";
        }
    }

    /// <summary>
    /// 复选框点击命令。
    /// IsEnabled 为 true 表示当前已启用，所以点击后要禁用；
    /// 反之表示当前已禁用，点击后要启用。
    /// </summary>
    [RelayCommand]
    private async Task ToggleAsync()
    {
        if (IsEnabled)
        {
            await _pluginManager.DisableAsync(Id);
        }
        else
        {
            await _pluginManager.EnableAsync(Id);
        }

        // 无效插件等情况下管理器可能不会改变 IsEnabled，
        // 主动通知一次，让复选框回到真实状态。
        OnPropertyChanged(nameof(IsEnabled));

        if (IsActive)
        {
            EnsureView();
        }
    }

    /// <summary>
    /// 底层 PluginDescriptor 状态变化时，通知界面刷新。
    /// 例如插件启动后 IsEnabled、StateText、View 都可能发生变化。
    /// </summary>
    private void OnDescriptorPropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(IsEnabled));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(HasView));
        OnPropertyChanged(nameof(View));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(ShowPlaceholder));
        OnPropertyChanged(nameof(PlaceholderTitle));
        OnPropertyChanged(nameof(PlaceholderText));
    }

    /// <summary>
    /// 取消事件订阅，避免窗口关闭后仍被插件对象引用。
    /// </summary>
    public void Dispose()
    {
        _descriptor.PropertyChanged -= OnDescriptorPropertyChanged;
    }
}