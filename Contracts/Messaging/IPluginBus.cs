using System;
using System.Threading;
using System.Threading.Tasks;

namespace Contracts.Messaging
{
    /// <summary>
    /// 跨插件消息的公共标记。消息类型必须定义在 Contracts 程序集中，
    /// 这样宿主和所有插件看到的才是同一个类型。
    /// </summary>
    public interface IPluginMessage
    {
        Guid MessageId { get; }
        DateTimeOffset OccurredAt { get; }
    }

    /// <summary>
    /// 处理器收到的消息上下文。来源插件 ID 由宿主填写，插件不能伪造。
    /// </summary>
    public sealed record MessageContext(
        string Topic,
        string SourcePluginId,
        Guid MessageId,
        DateTimeOffset OccurredAt,
        string? CorrelationId);

    /// <summary>
    /// 队列满时的处理策略。
    /// </summary>
    public enum BusOverflowPolicy
    {
        /// <summary>丢弃最旧的消息，适合状态、遥测等可丢失事件。</summary>
        DropOldest,

        /// <summary>丢弃新到的消息，保护已经排队的消息。</summary>
        DropNewest,

        /// <summary>等待队列有空位，适合需要可靠投递的工作项。</summary>
        Wait
    }

    /// <summary>
    /// 订阅选项。每个订阅者都有独立队列，慢消费者不会阻塞其他订阅者。
    /// </summary>
    public sealed record BusSubscriptionOptions
    {
        /// <summary>订阅名称，便于日志排查；为空时使用消息类型名。</summary>
        public string? Name { get; init; }

        /// <summary>队列容量。</summary>
        public int Capacity { get; init; } = 1024;

        /// <summary>队列满时的处理策略。</summary>
        public BusOverflowPolicy Overflow { get; init; } = BusOverflowPolicy.DropOldest;
    }

    /// <summary>
    /// 订阅句柄。释放后宿主不再向该订阅者投递消息。
    /// </summary>
    public interface IPluginSubscription : IAsyncDisposable
    {
        string Topic { get; }
        string Name { get; }
    }

    /// <summary>
    /// 宿主提供给插件的进程内消息总线。
    /// </summary>
    public interface IPluginBus
    {
        /// <summary>
        /// 订阅指定类型的消息。处理器在后台任务中执行，不占用发布者线程。
        /// </summary>
        IPluginSubscription Subscribe<TMessage>(
            Func<TMessage, MessageContext, CancellationToken, ValueTask> handler,
            BusSubscriptionOptions? options = null)
            where TMessage : class, IPluginMessage;

        /// <summary>
        /// 发布消息。返回时只保证消息已进入订阅者队列，不等待处理器执行完成。
        /// </summary>
        ValueTask PublishAsync<TMessage>(
            TMessage message,
            string? correlationId = null,
            CancellationToken cancellationToken = default)
            where TMessage : class, IPluginMessage;

        /// <summary>
        /// 尝试非阻塞发布。队列已满或当前没有订阅者时返回 false。
        /// 适合 PLC 轮询循环等不能等待的实时路径。
        /// </summary>
        bool TryPublish<TMessage>(
            TMessage message,
            string? correlationId = null)
            where TMessage : class, IPluginMessage;
    }
}
