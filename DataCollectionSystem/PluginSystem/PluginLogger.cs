using System;
using System.Collections.Generic;
using System.Text;
using Contracts;

namespace DataCollectionSystem.PluginSystem
{
    /// <summary>
    /// 插件日志器。
    /// 它把插件写出的日志加上时间、插件 ID 和级别，
    /// 再交给宿主统一显示。
    /// </summary>
    internal sealed class PluginLogger : IPluginLogger
    {
        private readonly string _pluginId;
        private readonly Action<string> _write;

        public PluginLogger(
            string pluginId,
            Action<string> write)
        {
            _pluginId = pluginId;
            _write = write;
        }

        public void Debug(string message)
            => Write("DEBUG", message);

        public void Info(string message)
            => Write("INFO", message);

        public void Warn(string message)
            => Write("WARN", message);

        public void Error(
            string message,
            Exception? exception = null)
            => Write("ERROR", message, exception);

        /// <summary>统一格式化并输出日志。</summary>
        private void Write(
            string level,
            string message,
            Exception? exception = null)
        {
            var log =
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] " +
                $"[{_pluginId}] [{level}] {message}";

            if (exception != null)
            {
                log += Environment.NewLine + exception;
            }

            _write(log);
        }
    }
}
