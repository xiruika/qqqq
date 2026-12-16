using System.Collections.Concurrent;
using System.Reflection;
using System.Threading.Channels;
using Contracts.Messaging;

namespace DataCollectionSystem.PluginSystem;

/// <summary>
/// 宿主中转的进程内插件消息总线。
///
/// 设计要点：
/// 1. 每个订阅者有独立的有界队列和消费任务，慢消费者不会阻塞发布者；
/// 2. 发布只负责入队，不直接执行订阅者代码；
/// 3. 跨插件消息类型必须位于 Contracts 程序集，避免 ALC 类型身份不一致；
/// 4. 每个插件通过 PluginBusSession 订阅，禁用插件时由宿主统一退订。
/// </summary>
internal sealed class PluginBus : IAsyncDisposable
{
    private readonly ConcurrentDictionary<Type, ISubscriptionGroup> _groups = new();
    private readonly Action<string> _log;
    private long _published;
    private long _delivered;
    private long _dropped;
    private long _failed;
    private int _disposed;

    public PluginBus(Action<string> log)
    {
        _log = log;
    }

    public PluginBusSession CreateSession(string pluginId)
    {
        ThrowIfDisposed();
        return new PluginBusSession(this, pluginId);
    }

    internal IPluginSubscription Subscribe<TMessage>(
        string subscriberPluginId,
        Func<TMessage, MessageContext, CancellationToken, ValueTask> handler,
        BusSubscriptionOptions? options)
        where TMessage : class, IPluginMessage
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(handler);
        EnsureSharedContract(typeof(TMessage));

        var group = (SubscriptionGroup<TMessage>)_groups.GetOrAdd(
            typeof(TMessage),
            _ => new SubscriptionGroup<TMessage>(
                _log,
                RecordPublished,
                RecordDelivered,
                RecordDropped,
                RecordFailed));

        return group.Add(subscriberPluginId, handler, options ?? new BusSubscriptionOptions());
    }

    internal ValueTask PublishAsync<TMessage>(
        string sourcePluginId,
        TMessage message,
        string? correlationId,
        CancellationToken cancellationToken)
        where TMessage : class, IPluginMessage
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(message);
        EnsureSharedContract(typeof(TMessage));

        return _groups.TryGetValue(typeof(TMessage), out var group)
            ? ((SubscriptionGroup<TMessage>)group).PublishAsync(
                sourcePluginId,
                message,
                correlationId,
                cancellationToken)
            : ValueTask.CompletedTask;
    }

    internal bool TryPublish<TMessage>(
        string sourcePluginId,
        TMessage message,
        string? correlationId)
        where TMessage : class, IPluginMessage
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return false;
        }

        ArgumentNullException.ThrowIfNull(message);
        EnsureSharedContract(typeof(TMessage));

        return _groups.TryGetValue(typeof(TMessage), out var group) &&
            ((SubscriptionGroup<TMessage>)group).TryPublish(
                sourcePluginId,
                message,
                correlationId);
    }

    public PluginBusMetrics GetMetrics()
    {
        return new PluginBusMetrics(
            Interlocked.Read(ref _published),
            Interlocked.Read(ref _delivered),
            Interlocked.Read(ref _dropped),
            Interlocked.Read(ref _failed));
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        var groups = _groups.Values.ToArray();
        await Task.WhenAll(groups.Select(group => group.DisposeAsync().AsTask()))
            .ConfigureAwait(false);

        _groups.Clear();
    }

    private static void EnsureSharedContract(Type type)
    {
        if (type.Assembly != typeof(IPluginMessage).Assembly)
        {
            throw new InvalidOperationException(
                $"跨插件消息类型必须定义在 Contracts 程序集中：{type.FullName}");
        }
    }

    private void RecordPublished() => Interlocked.Increment(ref _published);

    private void RecordDelivered() => Interlocked.Increment(ref _delivered);

    private void RecordDropped() => Interlocked.Increment(ref _dropped);

    private void RecordFailed() => Interlocked.Increment(ref _failed);

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(PluginBus));
        }
    }

    private interface ISubscriptionGroup : IAsyncDisposable
    {
    }

    private sealed class SubscriptionGroup<TMessage> : ISubscriptionGroup
        where TMessage : class, IPluginMessage
    {
        private readonly object _gate = new();
        private readonly List<Subscription<TMessage>> _subscriptions = [];
        private readonly Action<string> _log;
        private readonly Action _published;
        private readonly Action _delivered;
        private readonly Action _dropped;
        private readonly Action _failed;
        private int _disposed;

        public SubscriptionGroup(
            Action<string> log,
            Action published,
            Action delivered,
            Action dropped,
            Action failed)
        {
            _log = log;
            _published = published;
            _delivered = delivered;
            _dropped = dropped;
            _failed = failed;
        }

        public IPluginSubscription Add(
            string subscriberPluginId,
            Func<TMessage, MessageContext, CancellationToken, ValueTask> handler,
            BusSubscriptionOptions options)
        {
            var subscription = new Subscription<TMessage>(
                subscriberPluginId,
                handler,
                options,
                _log,
                _published,
                _delivered,
                _dropped,
                _failed,
                Remove);

            lock (_gate)
            {
                if (Volatile.Read(ref _disposed) == 0)
                {
                    _subscriptions.Add(subscription);
                    return subscription;
                }
            }

            subscription.DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw new ObjectDisposedException(nameof(SubscriptionGroup<TMessage>));
        }

        public ValueTask PublishAsync(
            string sourcePluginId,
            TMessage message,
            string? correlationId,
            CancellationToken cancellationToken)
        {
            Subscription<TMessage>[] snapshot;

            lock (_gate)
            {
                if (Volatile.Read(ref _disposed) != 0 || _subscriptions.Count == 0)
                {
                    return ValueTask.CompletedTask;
                }

                snapshot = _subscriptions.ToArray();
            }

            return PublishAllAsync(
                snapshot,
                sourcePluginId,
                message,
                correlationId,
                cancellationToken);
        }

        public bool TryPublish(
            string sourcePluginId,
            TMessage message,
            string? correlationId)
        {
            Subscription<TMessage>[] snapshot;

            lock (_gate)
            {
                if (Volatile.Read(ref _disposed) != 0 || _subscriptions.Count == 0)
                {
                    return false;
                }

                snapshot = _subscriptions.ToArray();
            }

            var accepted = false;

            foreach (var subscription in snapshot)
            {
                accepted |= subscription.TryPublish(
                    sourcePluginId,
                    message,
                    correlationId);
            }

            return accepted;
        }

        public async ValueTask DisposeAsync()
        {
            Subscription<TMessage>[] snapshot;

            lock (_gate)
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0)
                {
                    return;
                }

                snapshot = _subscriptions.ToArray();
                _subscriptions.Clear();
            }

            await Task.WhenAll(
                    snapshot.Select(subscription => subscription.DisposeAsync().AsTask()))
                .ConfigureAwait(false);
        }

        private static async ValueTask PublishAllAsync(
            IReadOnlyList<Subscription<TMessage>> subscriptions,
            string sourcePluginId,
            TMessage message,
            string? correlationId,
            CancellationToken cancellationToken)
        {
            List<Task>? pending = null;

            foreach (var subscription in subscriptions)
            {
                var operation = subscription.PublishAsync(
                    sourcePluginId,
                    message,
                    correlationId,
                    cancellationToken);

                if (operation.IsCompletedSuccessfully)
                {
                    operation.GetAwaiter().GetResult();
                    continue;
                }

                pending ??= [];
                pending.Add(operation.AsTask());
            }

            if (pending is { Count: > 0 })
            {
                await Task.WhenAll(pending).ConfigureAwait(false);
            }
        }

        private void Remove(Subscription<TMessage> subscription)
        {
            lock (_gate)
            {
                _subscriptions.Remove(subscription);
            }
        }
    }

    private sealed class Subscription<TMessage> : IPluginSubscription
        where TMessage : class, IPluginMessage
    {
        private readonly string _subscriberPluginId;
        private readonly Func<TMessage, MessageContext, CancellationToken, ValueTask> _handler;
        private readonly BusSubscriptionOptions _options;
        private readonly int _capacity;
        private readonly Channel<BusEnvelope<TMessage>> _channel;
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _worker;
        private readonly Action<string> _log;
        private readonly Action _published;
        private readonly Action _delivered;
        private readonly Action _dropped;
        private readonly Action _failed;
        private readonly Action<Subscription<TMessage>> _remove;
        private int _disposed;

        public Subscription(
            string subscriberPluginId,
            Func<TMessage, MessageContext, CancellationToken, ValueTask> handler,
            BusSubscriptionOptions options,
            Action<string> log,
            Action published,
            Action delivered,
            Action dropped,
            Action failed,
            Action<Subscription<TMessage>> remove)
        {
            _subscriberPluginId = subscriberPluginId;
            _handler = handler;
            _options = options;
            _log = log;
            _published = published;
            _delivered = delivered;
            _dropped = dropped;
            _failed = failed;
            _remove = remove;
            Topic = GetTopic(typeof(TMessage));

            var capacity = options.Capacity > 0 ? options.Capacity : 1024;
            _capacity = capacity;
            var fullMode = options.Overflow switch
            {
                BusOverflowPolicy.DropOldest => BoundedChannelFullMode.DropOldest,
                BusOverflowPolicy.DropNewest => BoundedChannelFullMode.DropNewest,
                _ => BoundedChannelFullMode.Wait
            };

            _channel = Channel.CreateBounded<BusEnvelope<TMessage>>(
                new BoundedChannelOptions(capacity)
                {
                    SingleReader = true,
                    SingleWriter = false,
                    FullMode = fullMode,
                    AllowSynchronousContinuations = false
                });

            _worker = Task.Run(ConsumeAsync);
        }

        public string Topic { get; }

        public string Name => _options.Name ?? typeof(TMessage).Name;

        public async ValueTask PublishAsync(
            string sourcePluginId,
            TMessage message,
            string? correlationId,
            CancellationToken cancellationToken)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            var envelope = new BusEnvelope<TMessage>(
                message,
                CreateContext(sourcePluginId, message, correlationId));

            try
            {
                if (_options.Overflow == BusOverflowPolicy.Wait)
                {
                    await _channel.Writer
                        .WriteAsync(envelope, cancellationToken)
                        .ConfigureAwait(false);
                }
                else if (!TryWriteEnvelope(envelope))
                {
                    _dropped();
                    return;
                }

                _published();
            }
            catch (ChannelClosedException)
            {
                // 订阅正在释放，丢弃即可。
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
        }

        public bool TryPublish(
            string sourcePluginId,
            TMessage message,
            string? correlationId)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return false;
            }

            var envelope = new BusEnvelope<TMessage>(
                message,
                CreateContext(sourcePluginId, message, correlationId));

            if (!TryWriteEnvelope(envelope))
            {
                _dropped();
                return false;
            }

            _published();
            return true;
        }

        private bool TryWriteEnvelope(BusEnvelope<TMessage> envelope)
        {
            var fullDrop = _options.Overflow == BusOverflowPolicy.DropOldest &&
                _channel.Reader.Count >= _capacity;
            if (!_channel.Writer.TryWrite(envelope))
                return false;
            if (fullDrop)
                _dropped();
            return true;
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _remove(this);
            _channel.Writer.TryComplete();

            try
            {
                await _worker.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                _cts.Cancel();

                try
                {
                    await _worker.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // 处理器不响应取消时也不能让宿主关闭无限等待。
                }
            }
            catch (Exception)
            {
                // 消费循环的异常已经记录过，这里只需要完成释放。
            }
            finally
            {
                // 处理器不响应取消时不要释放 CTS，避免后台任务继续访问 Token。
                if (_worker.IsCompleted)
                {
                    _cts.Dispose();
                }
            }
        }

        private async Task ConsumeAsync()
        {
            try
            {
                await foreach (var envelope in _channel.Reader
                    .ReadAllAsync(_cts.Token)
                    .ConfigureAwait(false))
                {
                    try
                    {
                        await _handler(
                            envelope.Message,
                            envelope.Context,
                            _cts.Token).ConfigureAwait(false);

                        _delivered();
                    }
                    catch (OperationCanceledException) when (_cts.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        _failed();
                        _log(
                            $"[总线] 订阅者 {_subscriberPluginId} 处理 " +
                            $"{Topic}/{Name} 失败：{ex.Message}");
                    }
                }
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                _failed();
                _log(
                    $"[总线] 订阅者 {_subscriberPluginId} 的 " +
                    $"{Topic}/{Name} 消费循环异常：{ex}");
            }
        }

        private MessageContext CreateContext(
            string sourcePluginId,
            TMessage message,
            string? correlationId)
        {
            return new MessageContext(
                Topic,
                sourcePluginId,
                message.MessageId,
                message.OccurredAt,
                correlationId);
        }

        private static string GetTopic(Type type)
        {
            return type.GetCustomAttribute<BusTopicAttribute>()?.Topic
                ?? type.FullName
                ?? type.Name;
        }
    }

    private sealed record BusEnvelope<TMessage>(
        TMessage Message,
        MessageContext Context);
}

/// <summary>
/// 一个插件专用的总线会话。插件只能通过它发布消息和订阅消息，
/// 宿主在插件禁用/释放时统一释放所有订阅。
/// </summary>
internal sealed class PluginBusSession : IPluginBus, IPluginRuntime, IAsyncDisposable
{
    private readonly PluginBus _owner;
    private readonly string _pluginId;
    private readonly List<IPluginSubscription> _subscriptions = [];
    private readonly object _gate = new();
    private int _disposed;

    public PluginBusSession(PluginBus owner, string pluginId)
    {
        _owner = owner;
        _pluginId = pluginId;
    }

    /// <summary>IPluginRuntime 的 Bus 入口，返回当前插件会话。</summary>
    public IPluginBus Bus => this;

    public IPluginSubscription Subscribe<TMessage>(
        Func<TMessage, MessageContext, CancellationToken, ValueTask> handler,
        BusSubscriptionOptions? options = null)
        where TMessage : class, IPluginMessage
    {
        ThrowIfDisposed();

        var subscription = _owner.Subscribe(_pluginId, handler, options);

        lock (_gate)
        {
            if (Volatile.Read(ref _disposed) == 0)
            {
                _subscriptions.Add(subscription);
                return subscription;
            }
        }

        subscription.DisposeAsync().AsTask().GetAwaiter().GetResult();
        throw new ObjectDisposedException(nameof(PluginBusSession));
    }

    public ValueTask PublishAsync<TMessage>(
        TMessage message,
        string? correlationId = null,
        CancellationToken cancellationToken = default)
        where TMessage : class, IPluginMessage
    {
        ThrowIfDisposed();

        return _owner.PublishAsync(
            _pluginId,
            message,
            correlationId,
            cancellationToken);
    }

    public bool TryPublish<TMessage>(
        TMessage message,
        string? correlationId = null)
        where TMessage : class, IPluginMessage
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return false;
        }

        return _owner.TryPublish(_pluginId, message, correlationId);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        IPluginSubscription[] snapshot;

        lock (_gate)
        {
            snapshot = _subscriptions.ToArray();
            _subscriptions.Clear();
        }

        await Task.WhenAll(
                snapshot.Select(subscription => subscription.DisposeAsync().AsTask()))
            .ConfigureAwait(false);
    }

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(PluginBusSession));
        }
    }
}

internal readonly record struct PluginBusMetrics(
    long Published,
    long Delivered,
    long Dropped,
    long Failed);
