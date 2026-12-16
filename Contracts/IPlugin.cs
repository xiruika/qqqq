using System;
using System.Collections.Generic;
using System.Text;

namespace Contracts
{
    /// <summary>
    /// 所有插件必须实现的统一生命周期接口。
    /// 接口只负责生命周期，不把界面、数据库等能力全部塞进来。
    ///
    /// 宿主调用顺序：
    /// InitializeAsync -> StartAsync -> StopAsync -> DisposeAsync。
    /// </summary>
    public interface IPlugin : IAsyncDisposable
    {
        /// <summary>
        /// 初始化插件。适合读取配置、准备对象。
        /// 由宿主在加载插件程序集后调用一次。
        /// </summary>
        Task InitializeAsync(
            IPluginContext context,
            CancellationToken cancellationToken);

        /// <summary>
        /// 启动插件。适合开始定时器、后台任务、数据监听等。
        /// 初始化成功后由宿主调用。
        /// </summary>
        Task StartAsync(
            CancellationToken cancellationToken);

        /// <summary>
        /// 停止插件。禁用插件或关闭宿主时调用。
        /// 建议实现成可重复调用而不出错的幂等方法。
        /// </summary>
        Task StopAsync(
            CancellationToken cancellationToken);
    }
}
