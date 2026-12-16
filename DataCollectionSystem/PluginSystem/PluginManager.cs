using System.Collections.ObjectModel;
using System.IO;
using System.Reflection;
using System.Windows;
using Contracts;

namespace DataCollectionSystem.PluginSystem;

/// <summary>
/// 插件管理器：负责插件的发现、启用、禁用、停止和释放。
///
/// 它不关心插件具体做什么，只关心：
/// 1. Plugins 目录里有哪些插件清单；
/// 2. 用户上次启用了哪些插件；
/// 3. 如何加载/卸载插件 dll；
/// 4. 如何把启用状态保存到配置文件。
/// </summary>
public sealed class PluginManager : IAsyncDisposable
{
    // 插件列表。使用 ObservableCollection，界面可以自动感知新增插件。
    private readonly ObservableCollection<PluginDescriptor> _plugins = new();

    // 负责读写“哪些插件已启用”的 JSON 配置。
    private readonly PluginSettingsStore _settings;

    // 宿主级消息总线，所有插件通过各自会话共享。
    private readonly PluginBus _bus;

    private bool _disposed;

    public PluginManager(string? pluginRoot = null)
    {
        // 默认插件目录是：宿主 exe 所在目录/Plugins。
        PluginRoot = pluginRoot ??
            Path.Combine(AppContext.BaseDirectory, "Plugins");

        _settings = new PluginSettingsStore(LogHost);
        _bus = new PluginBus(LogHost);

        // 对外只暴露只读集合，防止界面随意增删插件。
        Plugins = new ReadOnlyObservableCollection<PluginDescriptor>(_plugins);
    }

    /// <summary>
    /// 插件根目录，默认为宿主程序目录下的 Plugins 文件夹。
    /// </summary>
    public string PluginRoot { get; }

    public ReadOnlyObservableCollection<PluginDescriptor> Plugins { get; }

    /// <summary>
    /// 宿主与插件写入的日志。
    /// </summary>
    public event EventHandler<string>? LogReceived;

    /// <summary>
    /// 扫描插件清单。只读取 json，不加载插件 dll。
    /// 这样即使某个插件坏了，也不会影响宿主启动。
    /// </summary>
    public Task DiscoverAsync(CancellationToken cancellationToken = default)
    {
        // 每次重新扫描前先清空旧列表。
        _plugins.Clear();

        if (!Directory.Exists(PluginRoot))
        {
            LogHost($"插件目录不存在：{PluginRoot}");
            return Task.CompletedTask;
        }

        foreach (var manifestPath in EnumerateManifestFiles())
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var manifest = PluginManifest.Load(manifestPath);

                if (_plugins.Any(plugin => string.Equals(
                        plugin.Id,
                        manifest.Id,
                        StringComparison.OrdinalIgnoreCase)))
                {
                    LogHost(
                        $"发现重复插件 ID：{manifest.Id}，已跳过 {manifestPath}");
                    continue;
                }

                var pluginDirectory = Path.GetDirectoryName(manifestPath)!;

                var entryAssembly = string.IsNullOrWhiteSpace(manifest.EntryAssembly)
                    ? Path.GetFileNameWithoutExtension(manifestPath) + ".dll"
                    : manifest.EntryAssembly;

                var assemblyPath = Path.GetFullPath(
                    Path.Combine(pluginDirectory, entryAssembly));

                var pluginDirectoryFull =
                    Path.GetFullPath(pluginDirectory) + Path.DirectorySeparatorChar;

                if (!assemblyPath.StartsWith(
                        pluginDirectoryFull,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        "entryAssembly 必须位于插件所在目录内。");
                }

                // 清单读取成功后，先创建一个“未启用”的描述对象。
                // 这时不加载 dll，只有用户勾选启用时才加载。
                var descriptor = new PluginDescriptor(
                    manifest,
                    manifestPath,
                    pluginDirectory,
                    assemblyPath);

                if (File.Exists(assemblyPath))
                {
                    descriptor.State = PluginState.Disabled;
                }
                else
                {
                    // 清单存在但 dll 不存在，标记为无效，方便界面显示错误。
                    descriptor.State = PluginState.Invalid;
                    descriptor.Error = $"找不到插件程序集：{assemblyPath}";
                }

                _plugins.Add(descriptor);

                LogHost($"发现插件：{manifest.Name} ({manifest.Id})");
            }
            catch (Exception ex)
            {
                LogHost($"读取插件清单失败“{manifestPath}”：{ex.Message}");
            }
        }

        LogHost($"插件发现完成，共 {_plugins.Count} 个。");
        return Task.CompletedTask;
    }

    /// <summary>
    /// 从配置恢复启用状态。
    ///
    /// 规则：
    /// - 配置文件不存在（第一次运行）：默认启用全部插件；
    /// - 配置文件存在：只启用文件里记录的插件；
    /// - 配置文件存在但列表为空：全部插件保持禁用。
    /// </summary>
    public async Task RestoreEnabledAsync(
        CancellationToken cancellationToken = default)
    {
        var enabledIds = _settings.Load();
        var firstRun = enabledIds is null;

        foreach (var descriptor in _plugins)
        {
            var enabled = firstRun ||
                (enabledIds is not null && enabledIds.Contains(descriptor.Id));

            if (!enabled)
            {
                // 用户上次关闭了这个插件：只更新状态，不加载 dll。
                descriptor.IsEnabled = false;

                if (descriptor.State != PluginState.Invalid)
                {
                    descriptor.State = PluginState.Disabled;
                }

                continue;
            }

            // 用户上次启用了这个插件：现在才真正加载并启动它。
            await EnableAsync(descriptor.Id, cancellationToken);
        }

        if (firstRun)
        {
            SaveEnabled();
        }
    }

    /// <summary>
    /// 启用插件：加载程序集、创建实例、初始化、启动。
    /// 启用成功后，插件 ID 会写入配置文件。
    /// </summary>
    public async Task EnableAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        var descriptor = Find(id);

        if (descriptor is null)
        {
            return;
        }

        // 同一个插件的生命周期操作必须排队，避免重复点击导致并发加载。
        await descriptor.Gate.WaitAsync(cancellationToken);

        try
        {
            if (descriptor.State is
                PluginState.Running or
                PluginState.Loading or
                PluginState.Starting)
            {
                descriptor.IsEnabled = true;
                return;
            }

            if (descriptor.State == PluginState.Invalid)
            {
                return;
            }

            if (descriptor.Plugin is not null)
            {
                await CleanupAsync(descriptor);
            }

            // 先把用户选择标记为“已启用”，并立即保存。
            // 这样即使插件启动失败，下次启动仍会尝试加载它。
            descriptor.Error = null;
            descriptor.IsEnabled = true;
            descriptor.State = PluginState.Loading;
            descriptor.Disposed = false;
            descriptor.Started = false;
            descriptor.HasView = false;
            SaveEnabled();

            // 每个插件创建独立的日志器、数据目录和总线会话。
            var logger = new PluginLogger(descriptor.Id, Log);
            var dataDirectory = GetDataDirectory(descriptor);
            Directory.CreateDirectory(dataDirectory);

            var busSession = _bus.CreateSession(descriptor.Id);
            var context = new PluginContext(
                descriptor.Id,
                descriptor.PluginDirectory,
                dataDirectory,
                logger,
                busSession);
            descriptor.BusSession = busSession;

            // 每个插件使用独立的 AssemblyLoadContext，
            // 这样禁用时可以卸载它的 dll，也能隔离第三方依赖。
            var loadContext = new PluginLoadContext(descriptor.PluginDirectory);

            descriptor.Context = context;
            descriptor.LoadContext = loadContext;

            var assembly = loadContext.LoadFromAssemblyPath(
                descriptor.AssemblyPath);

            // 根据清单中的 entryType 找到入口类；找不到就报错。
            var pluginType = ResolvePluginType(assembly, descriptor);

            var plugin = Activator.CreateInstance(pluginType) as IPlugin
                ?? throw new InvalidOperationException(
                    $"无法创建插件实例：{pluginType.FullName}");

            descriptor.Plugin = plugin;

            // 插件如果实现了 IPluginViewProvider，就说明它有界面。
            descriptor.HasView = plugin is IPluginViewProvider;

            // 生命周期顺序：Loaded -> Starting -> Running。
            descriptor.State = PluginState.Loaded;
            descriptor.State = PluginState.Starting;

            await plugin.InitializeAsync(context, cancellationToken);

            await plugin.StartAsync(cancellationToken);

            descriptor.Started = true;
            descriptor.State = PluginState.Running;

            SaveEnabled();
            LogHost($"插件已启用：{descriptor.Name} ({descriptor.Id})");
        }
        catch (Exception ex)
        {
            descriptor.Error = ex.Message;
            descriptor.State = PluginState.Faulted;

            LogHost($"启用插件失败“{descriptor.Name}”：{ex}");

            await CleanupAsync(descriptor);
            SaveEnabled();
        }
        finally
        {
            descriptor.Gate.Release();
        }
    }

    /// <summary>
    /// 禁用插件：释放界面、停止、释放实例、卸载加载上下文。
    /// 禁用状态会立即写入配置文件，所以重启后不会自动启用。
    /// </summary>
    public async Task DisableAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        var descriptor = Find(id);

        if (descriptor is null)
        {
            return;
        }

        await descriptor.Gate.WaitAsync(cancellationToken);

        try
        {
            // 先记录“用户已禁用”，即使后面停止过程失败，
            // 重启后也不会自动启用这个插件。
            descriptor.IsEnabled = false;
            SaveEnabled();

            if (descriptor.State is PluginState.Disabled or PluginState.Unloaded
                && descriptor.Plugin is null)
            {
                return;
            }

            descriptor.State = PluginState.Stopping;

            // 先释放右侧界面，再停止插件，避免界面继续访问正在停止的插件。
            ReleaseViewOnUi(descriptor);

            if (descriptor.Plugin is not null && descriptor.Started)
            {
                try
                {
                    await descriptor.Plugin.StopAsync(cancellationToken);
                }
                catch (Exception ex)
                {
                    descriptor.Error = ex.Message;
                    LogHost($"停止插件失败“{descriptor.Name}”：{ex}");
                }
            }

            descriptor.Started = false;
            descriptor.State = PluginState.Stopped;

            await CleanupAsync(descriptor);

            descriptor.State = PluginState.Disabled;

            LogHost($"插件已禁用：{descriptor.Name} ({descriptor.Id})");
        }
        catch (Exception ex)
        {
            descriptor.Error = ex.Message;
            descriptor.State = PluginState.Faulted;

            LogHost($"禁用插件失败“{descriptor.Name}”：{ex}");

            await CleanupAsync(descriptor);
            SaveEnabled();
        }
        finally
        {
            descriptor.Gate.Release();
        }
    }

    /// <summary>
    /// 关闭宿主时调用。
    /// 这里只停止/释放插件，不会把 IsEnabled 改成 false，
    /// 否则下次启动就记不住用户之前启用了哪些插件。
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // 倒序关闭，最后加载的插件先释放。
        // 只停止和释放插件，不修改 IsEnabled，
        // 这样下次启动才能恢复用户上一次的启用/禁用选择。
        for (var index = _plugins.Count - 1; index >= 0; index--)
        {
            var descriptor = _plugins[index];

            await descriptor.Gate.WaitAsync(CancellationToken.None);

            try
            {
                if (descriptor.Plugin is null)
                {
                    continue;
                }

                descriptor.State = PluginState.Stopping;
                ReleaseViewOnUi(descriptor);

                if (descriptor.Started)
                {
                    try
                    {
                        await descriptor.Plugin.StopAsync(CancellationToken.None);
                    }
                    catch (Exception ex)
                    {
                        LogHost(
                            $"停止插件失败“{descriptor.Name}”：{ex.Message}");
                    }
                }

                descriptor.Started = false;
                descriptor.State = PluginState.Stopped;

                await CleanupAsync(descriptor);

                descriptor.State = PluginState.Unloaded;
            }
            finally
            {
                descriptor.Gate.Release();
            }
        }

        SaveEnabled();

        var metrics = _bus.GetMetrics();
        await _bus.DisposeAsync();

        LogHost(
            $"所有插件已停止。消息总线：发布 {metrics.Published}，" +
            $"投递 {metrics.Delivered}，丢弃 {metrics.Dropped}，失败 {metrics.Failed}。");
    }

    /// <summary>
    /// 清理一个插件的运行时资源：
    /// 释放界面、调用插件的 DisposeAsync、卸载程序集。
    /// 不修改 IsEnabled，因为启用/禁用状态由调用方决定。
    /// </summary>
    private async Task CleanupAsync(PluginDescriptor descriptor)
    {
        ReleaseViewOnUi(descriptor);

        // 先释放所有总线订阅，确保停止后不会再有回调进入即将释放的插件。
        // 同时必须在卸载程序集之前完成退订，否则总线会继续持有插件委托。
        if (descriptor.BusSession is not null)
        {
            try
            {
                await descriptor.BusSession.DisposeAsync();
            }
            catch (Exception ex)
            {
                LogHost($"释放插件“{descriptor.Name}”的消息总线会话失败：{ex.Message}");
            }

            descriptor.BusSession = null;
        }

        var plugin = descriptor.Plugin;

        if (plugin is not null && !descriptor.Disposed)
        {
            try
            {
                await plugin.DisposeAsync();
            }
            catch (Exception ex)
            {
                LogHost(
                    $"释放插件“{descriptor.Name}”失败：{ex.Message}");
            }

            descriptor.Disposed = true;
        }

        descriptor.Plugin = null;
        descriptor.Context = null;
        descriptor.Started = false;
        descriptor.HasView = false;
        descriptor.View = null;

        descriptor.LoadContext?.Unload();
        descriptor.LoadContext = null;
    }

    /// <summary>
    /// 找到插件入口类。
    /// 优先使用 json 中指定的 entryType；
    /// 如果没写，就自动查找程序集里唯一的 IPlugin 实现。
    /// </summary>
    private static Type ResolvePluginType(
        Assembly assembly,
        PluginDescriptor descriptor)
    {
        if (!string.IsNullOrWhiteSpace(descriptor.EntryType))
        {
            var type = assembly.GetType(
                descriptor.EntryType,
                throwOnError: true)!;

            if (!typeof(IPlugin).IsAssignableFrom(type))
            {
                throw new InvalidOperationException(
                    $"入口类型未实现 IPlugin：{descriptor.EntryType}");
            }

            return type;
        }

        Type[] types;

        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types
                .Where(type => type is not null)
                .Cast<Type>()
                .ToArray();
        }

        var pluginTypes = types
            .Where(type =>
                !type.IsAbstract &&
                typeof(IPlugin).IsAssignableFrom(type))
            .ToArray();

        return pluginTypes.Length switch
        {
            1 => pluginTypes[0],
            0 => throw new InvalidOperationException(
                "程序集中没有找到 IPlugin 实现。"),
            _ => throw new InvalidOperationException(
                "程序集中存在多个 IPlugin 实现，请在插件清单中指定 entryType。")
        };
    }

    /// <summary>
    /// 计算插件数据目录：
    /// - 扁平布局：Plugins/Calculator.dll -> Plugins/Calculator/data
    /// - 子目录布局：Plugins/Calculator/Calculator.dll -> Plugins/Calculator/data
    /// </summary>
    private string GetDataDirectory(PluginDescriptor descriptor)
    {
        var pluginDirectory = Path.GetFullPath(descriptor.PluginDirectory);
        var pluginRoot = Path.GetFullPath(PluginRoot);

        var isFlatLayout = string.Equals(
            pluginDirectory.TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar),
            pluginRoot.TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

        var pluginDataRoot = isFlatLayout
            ? Path.Combine(
                pluginDirectory,
                Path.GetFileNameWithoutExtension(descriptor.AssemblyPath))
            : pluginDirectory;

        return Path.Combine(pluginDataRoot, "data");
    }

    /// <summary>
    /// 查找插件清单文件。
    /// 同时支持两种布局：
    /// 1. Plugins/Calculator.json（扁平）；
    /// 2. Plugins/Calculator/Calculator.json（每个插件一个子目录）。
    /// 这里只扫描一层子目录，不会把 data 目录里的 json 当成插件。
    /// </summary>
    private IEnumerable<string> EnumerateManifestFiles()
    {
        foreach (var file in Directory.EnumerateFiles(
                     PluginRoot,
                     "*.json",
                     SearchOption.TopDirectoryOnly))
        {
            if (!file.EndsWith(
                    ".deps.json",
                    StringComparison.OrdinalIgnoreCase))
            {
                yield return file;
            }
        }

        foreach (var directory in Directory.EnumerateDirectories(PluginRoot))
        {
            foreach (var file in Directory.EnumerateFiles(
                         directory,
                         "*.json",
                         SearchOption.TopDirectoryOnly))
            {
                if (!file.EndsWith(
                        ".deps.json",
                        StringComparison.OrdinalIgnoreCase))
                {
                    yield return file;
                }
            }
        }
    }

    /// <summary>根据插件 ID 查找描述对象，忽略大小写。</summary>
    private PluginDescriptor? Find(string id)
    {
        return _plugins.FirstOrDefault(plugin =>
            string.Equals(
                plugin.Id,
                id,
                StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 把所有 IsEnabled = true 的插件 ID 写入配置文件。
    /// 配置文件不存在、损坏或保存失败都不会让程序崩溃。
    /// </summary>
    private void SaveEnabled()
    {
        _settings.Save(
            _plugins
                .Where(plugin => plugin.IsEnabled)
                .Select(plugin => plugin.Id));
    }

    /// <summary>
    /// WPF 控件只能在 UI 线程释放。
    /// 如果当前已经在 UI 线程，直接执行；否则切到 UI 线程。
    /// </summary>
    private static void ReleaseViewOnUi(PluginDescriptor descriptor)
    {
        var application = Application.Current;

        if (application is null || application.Dispatcher.CheckAccess())
        {
            descriptor.ReleaseView();
            return;
        }

        application.Dispatcher.Invoke(descriptor.ReleaseView);
    }

    /// <summary>把日志发给订阅者（主窗口 ViewModel）。</summary>
    private void Log(string message)
    {
        LogReceived?.Invoke(this, message);
    }

    /// <summary>宿主自己产生的日志，加上时间和“宿主”标记。</summary>
    private void LogHost(string message)
    {
        Log($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [宿主] {message}");
    }
}
