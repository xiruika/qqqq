using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using DataCollectionSystem.ViewModels;

namespace DataCollectionSystem.Views;

/// <summary>
/// 主窗口。
/// 界面显示交给 XAML 和 MainWindowViewModel，
/// 这里只保留“窗口生命周期”相关的少量代码。
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private bool _closing;

    public MainWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();

        // 把 ViewModel 设为窗口的 DataContext，
        // XAML 中的 {Binding ...} 就会从这里取数据。
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    /// <summary>
    /// 窗口显示后，再扫描插件并恢复上次的启用状态。
    /// 这样窗口可以先显示出来，不会在构造函数里做耗时工作。
    /// </summary>
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.InitializeAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                ex.ToString(),
                "初始化失败",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// 关闭窗口前先停止并释放插件。
    /// WPF 的 Closing 事件是同步的，所以这里先取消本次关闭，
    /// 等异步清理完成后再调用 Close() 真正关闭窗口。
    /// </summary>
    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        e.Cancel = true;
        IsEnabled = false;

        try
        {
            await _viewModel.DisposeAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                ex.ToString(),
                "关闭失败",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            //Close();
            // 关键：等当前 Closing 事件返回后，再真正关闭窗口
            Dispatcher.BeginInvoke(
                new Action(Close),
                System.Windows.Threading.DispatcherPriority.Background);
        }
    }

    /// <summary>
    /// 日志文本框内容变化时自动滚动到最后一行。
    /// 这是纯粹的界面行为，所以留在窗口代码里，不放进 ViewModel。
    /// </summary>
    private void OnLogTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox textBox)
        {
            textBox.ScrollToEnd();
        }
    }
}