using Contracts.Messaging;
using System;
using System.Collections.Generic;
using System.Text;

namespace Contracts
{
    /// <summary>
    /// 插件运行上下文。
    /// 这里只放插件最基础、最通用的信息，避免变成“什么都能做”的上帝接口。
    /// 跨插件消息总线等扩展能力通过 Runtime 暴露，不继续把数据库、界面等能力塞进来。
    /// </summary>
    public interface IPluginContext
    {
        /// <summary>
        /// 当前插件 ID，来自插件清单 Calculator.json 的 id。
        /// </summary>
        string PluginId { get; }

        /// <summary>
        /// 当前插件所在目录，例如 Plugins/Calculator。
        /// 这个目录通常是只读的，不要把业务数据写在这里。
        /// </summary>
        string PluginDirectory { get; }

        /// <summary>
        /// 插件自己的可写数据目录，例如 Plugins/Calculator/data。
        /// 插件应把运行时产生的文件写到这个目录。
        /// </summary>
        string DataDirectory { get; }

        /// <summary>
        /// 插件日志服务。宿主会把日志显示到主界面的“运行日志”区域。
        /// </summary>
        IPluginLogger Logger { get; }

        /// <summary>
        /// 宿主提供给插件的跨插件运行时能力，例如消息总线。
        /// </summary>
        IPluginRuntime Runtime { get; }
    }
}



