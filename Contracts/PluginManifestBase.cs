using System;
using System.Collections.Generic;
using System.Text;

namespace Contracts
{
    /// <summary>
    /// 清单父类。泛型参数自动绑定插件入口类型，
    /// 子类不需要再手写 EntryType。
    /// </summary>
    public abstract class PluginManifestBase<TPlugin> : IPluginManifest
        where TPlugin : IPlugin         //传入的泛型参数 TPlugin 必须实现 IPlugin 接口（或者继承自 IPlugin）
    {
        public abstract string Id { get; }
        public abstract string Name { get; }
        public abstract string Description { get; }
        public abstract string Author { get; }
        public abstract string Version { get; }

        public Type EntryType => typeof(TPlugin);
    }
}
