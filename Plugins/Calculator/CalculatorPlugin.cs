using System.IO;
using System.Windows;
using Contracts;
using Plugins.Calculator.ViewModels;
using Plugins.Calculator.Views;

namespace Plugins.Calculator;

/// <summary>
/// 示例插件：计算器。
/// 它同时实现了 IPlugin（生命周期）和 IPluginViewProvider（有界面）。
/// </summary>
public sealed class CalculatorPlugin : IPlugin, IPluginViewProvider
{
    private IPluginContext? _context;
    private CalculatorView? _view;

    /// <summary>
    /// 初始化插件。
    /// 这里只做轻量工作：保存上下文、准备数据目录。
    /// </summary>
    public Task InitializeAsync(
        IPluginContext context,
        CancellationToken cancellationToken)
    {
        _context = context;

        try
        {
            // 数据目录由宿主准备好，插件自己的文件应写在这里。
            Directory.CreateDirectory(context.DataDirectory);
            context.Logger.Info($"计算器插件数据目录：{context.DataDirectory}");
        }
        catch (Exception ex)
        {
            context.Logger.Warn($"无法创建插件数据目录：{ex.Message}");
        }

        context.Logger.Info("计算器插件初始化完成。");
        return Task.CompletedTask;
    }

    /// <summary>
    /// 启动插件。计算器没有后台任务，所以只写一条日志。
    /// </summary>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _context?.Logger.Info("计算器插件已启动。");
        return Task.CompletedTask;
    }

    /// <summary>
    /// 停止插件。释放界面引用，避免禁用后还占用 WPF 对象。
    /// </summary>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _context?.Logger.Info("计算器插件已停止。");
        _view = null;
        return Task.CompletedTask;
    }

    /// <summary>
    /// 创建计算器界面。
    /// 界面使用 CalculatorViewModel 作为 DataContext，实现 MVVM。
    /// </summary>
    public FrameworkElement CreateView()
    {
        _view ??= new CalculatorView
        {
            DataContext = new CalculatorViewModel()
        };

        return _view;
    }

    /// <summary>
    /// 释放插件持有的引用。宿主会在禁用插件时调用。
    /// </summary>
    public ValueTask DisposeAsync()
    {
        _view = null;
        _context = null;
        return ValueTask.CompletedTask;
    }
}