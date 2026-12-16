using System.IO;
using System.Reflection;
using System.Runtime.Loader;

namespace DataCollectionSystem.PluginSystem;

/// <summary>
/// 每个插件独立的可卸载加载上下文。
/// Contracts 由默认 ALC 提供，保证 IPlugin 类型身份一致。
/// </summary>
internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private readonly string _pluginDirectory;

    public PluginLoadContext(string pluginDirectory)
        : base(
            $"Plugin:{Path.GetFileName(pluginDirectory)}:{Guid.NewGuid():N}",
            isCollectible: true)
    {
        _pluginDirectory = pluginDirectory;
    }

    /// <summary>
    /// 当插件需要某个程序集时，运行时会调用这里。
    /// 返回 null 表示“让默认加载上下文继续查找”。
    /// </summary>
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var name = assemblyName.Name;

        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        if (string.Equals(name, "Contracts", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "DataCollectionSystem", StringComparison.OrdinalIgnoreCase))
        {
            // Contracts 必须由宿主提供，保证 IPlugin 类型只有一个。
            // 如果插件目录里误带了 Contracts.dll，也不能加载它。
            return null;
        }

        if (string.Equals(name, "System.IO.Ports", StringComparison.OrdinalIgnoreCase))
        {
            // .NET Framework 第三方库通过 System.dll 的类型转发引用
            // System.IO.Ports，转发目标由默认 ALC 解析。这里必须交给默认
            // ALC，使用宿主引用的同一份程序集，避免加载出两个类型身份。
            return null;
        }

        // 优先加载插件目录里的第三方 dll。
        var localPath = Path.Combine(_pluginDirectory, name + ".dll");

        if (File.Exists(localPath))
        {
            return LoadFromAssemblyPath(localPath);
        }

        // 插件目录没有时，回退到默认 ALC，例如 WPF、.NET 基础库。
        return null;
    }

    /// <summary>
    /// 加载插件目录里的原生 dll（如果有）。
    /// 找不到时返回 IntPtr.Zero，让运行时继续按默认规则查找。
    /// </summary>
    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var localPath = Path.Combine(
            _pluginDirectory,
            unmanagedDllName + ".dll");

        return File.Exists(localPath)
            ? LoadUnmanagedDllFromPath(localPath)
            : IntPtr.Zero;
    }
}