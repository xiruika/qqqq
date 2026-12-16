namespace Contracts.Messaging
{
    /// <summary>
    /// 宿主提供给插件的运行时能力集合。
    /// 这里只放跨插件协作需要的基础服务，不要把数据库、界面等业务能力全部塞进来。
    /// </summary>
    public interface IPluginRuntime
    {
        /// <summary>进程内插件消息总线。</summary>
        IPluginBus Bus { get; }
    }
}
