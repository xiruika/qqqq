using System;
using System.Collections.Generic;
using System.Text;

namespace DataCollectionSystem.PluginSystem
{
    /// <summary>
    /// 插件生命周期状态。
    /// 界面会根据这些状态显示“已禁用 / 加载中 / 运行中 / 异常”等文字。
    /// </summary>
    public enum PluginState
    {
        Discovered,  // 已发现清单，但还没决定是否启用
        Disabled,    // 用户关闭了插件，或者插件尚未启用
        Loading,     // 正在加载 dll、创建插件实例
        Loaded,      // 初始化完成，但还没开始工作
        Starting,    // 正在调用 StartAsync
        Running,     // 正常运行中
        Stopping,    // 正在调用 StopAsync
        Stopped,     // 已停止，但还没释放资源
        Unloading,   // 正在卸载插件程序集
        Unloaded,    // 已卸载
        Faulted,     // 加载、启动或停止过程中发生异常
        Invalid      // 清单存在但 dll 缺失，或配置无效
    }
}
