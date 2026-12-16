using System;
using System.Collections.Generic;
using System.Text;

namespace Contracts
{
    /// <summary>
    /// 插件清单元数据。每个插件实现一个这样的类，
    /// 编译后由 PluginManifestGenerator 序列化成 json。
    /// </summary>
    public interface IPluginManifest
    {
        string Id { get; }
        string Name { get; }
        string Description { get; }
        string Author { get; }
        string Version { get; }

        /// <summary>插件入口类型，必须实现 IPlugin。</summary>
        Type EntryType { get; }
    }
}
