using DataCollectionSystem.Logging;
using DataCollectionSystem.PluginSystem;
using DataCollectionSystem.ViewModels;
using DataCollectionSystem.Views;
using System.IO;
using System.Reflection.Metadata;
using System.Windows;

namespace DataCollectionSystem
{
    /// <summary>
    /// 应用程序入口。
    /// 这里负责组装“插件管理器 + 主窗口 ViewModel + 主窗口”，
    /// 这样 MainWindow 本身不需要自己创建插件管理器，职责更清楚。
    /// </summary>
    public partial class App : Application
    {
        private CsvLogWriter? _logWriter;
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // 1. 创建插件管理器：负责扫描、加载、启用/禁用插件。
            var pluginManager = new PluginManager();

            // 与 exe、Plugins 同级
            _logWriter = new CsvLogWriter(
                Path.Combine(AppContext.BaseDirectory, "日志"));
            // 先订阅，保证窗口加载后 DiscoverAsync 的日志也能落盘
            pluginManager.LogReceived += OnLogReceived;

            // 2. 创建主窗口的 ViewModel，并把管理器注入进去。
            var viewModel = new MainWindowViewModel(pluginManager);

            // 3. 创建主窗口，设置 DataContext，然后显示。
            var window = new MainWindow(viewModel);

            MainWindow = window;
            window.Show();
        }
        private void OnLogReceived(object? sender, string message)
        {
            _logWriter?.Write(message);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _logWriter?.Dispose();
            base.OnExit(e);
        }
    }
}
