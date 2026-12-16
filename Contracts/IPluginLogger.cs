using System;
using System.Collections.Generic;
using System.Text;

namespace Contracts
{

    /// <summary>
    /// 插件日志接口。
    /// 插件通过 IPluginContext.Logger 拿到这个对象，把运行信息写到宿主日志中。
    /// </summary>
    public interface IPluginLogger
    {
        /// <summary>
        /// 调试信息，一般用于开发阶段排查问题。
        /// </summary>
        void Debug(string message);

        /// <summary>
        /// 普通信息，例如“插件已启动”。
        /// </summary>
        void Info(string message);

        /// <summary>
        /// 警告信息，例如“数据目录不可写”，但插件仍可继续运行。
        /// </summary>
        void Warn(string message);

        /// <summary>
        /// 错误信息。传入 exception 时，日志中会同时输出异常堆栈。
        /// </summary>
        void Error(
            string message,
            Exception? exception = null);
    }

}
