using Contracts;
using Contracts.Messaging;

namespace DataCollectionSystem.PluginSystem;

/// <summary>
/// IPluginContext 的宿主实现。
/// 每个插件实例都会拿到自己的 PluginContext，
/// 其中包含自己的 ID、目录、数据目录、日志器和跨插件运行时能力。
/// </summary>
internal sealed class PluginContext : IPluginContext
{
    public PluginContext(
        string pluginId,
        string pluginDirectory,
        string dataDirectory,
        IPluginLogger logger,
        IPluginRuntime runtime)
    {
        PluginId = pluginId;
        PluginDirectory = pluginDirectory;
        DataDirectory = dataDirectory;
        Logger = logger;
        Runtime = runtime;
    }

    /// <summary>插件唯一标识。</summary>
    public string PluginId { get; }

    /// <summary>插件所在目录（只读），例如 Plugins/Calculator。</summary>
    public string PluginDirectory { get; }

    /// <summary>插件可写数据目录，例如 Plugins/Calculator/data。</summary>
    public string DataDirectory { get; }

    /// <summary>插件日志器。</summary>
    public IPluginLogger Logger { get; }

    /// <summary>跨插件运行时能力，例如消息总线。</summary>
    public IPluginRuntime Runtime { get; }
}