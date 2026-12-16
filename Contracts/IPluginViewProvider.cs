using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;

namespace Contracts
{
    /// <summary>
    /// 有界面的插件实现这个“可选接口”。
    /// 没有界面的后台插件不需要实现它。
    ///
    /// 注意：CreateView 必须由宿主在 UI 线程调用，
    /// 因为 WPF 控件只能在创建它的 UI 线程上操作。
    /// </summary>
    public interface IPluginViewProvider
    {
        /// <summary>
        /// 创建插件界面。
        /// 通常返回一个 UserControl，并在这里设置它的 DataContext。
        /// </summary>
        FrameworkElement CreateView();
    }
}
