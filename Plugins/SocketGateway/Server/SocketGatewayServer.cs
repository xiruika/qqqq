using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using Plugins.SocketGateway.Configuration;
using Plugins.SocketGateway.Protocol;

namespace Plugins.SocketGateway.Server;

internal enum SocketLogLevel
{
    Info,
    Warn,
    Error
}

internal sealed record SocketClientInfo(
    int Slot,
    string RemoteAddress,
    DateTimeOffset ConnectedAt,
    DateTimeOffset LastActivity,
    long BytesReceived,
    long BytesSent);

internal sealed record SocketServerStatus(
    bool Running,
    string ListenIp,
    int ListenPort,
    int MaxClients,
    IReadOnlyList<SocketClientInfo> Clients);

/// <summary>
/// TCP 服务端：接受旧 MYSocket 客户端连接，按旧协议收发 BinaryFormatter(NRBF) 报文。
/// 旧协议没有长度前缀，由解码器按 NRBF 结束标记切分 TCP 流。
/// </summary>
internal sealed class SocketGatewayServer : IAsyncDisposable
{
    private readonly SocketGatewayConfiguration _settings;
    private readonly Func<LegacyMessage, CancellationToken, ValueTask> _onMessage;
    private readonly Action<SocketLogLevel, string> _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private readonly ConcurrentDictionary<int, ClientSession> _clients = [];
    private readonly Dictionary<int, Task> _clientTasks = [];
    private readonly bool[] _slotUsed;
    private readonly object _slotGate = new();
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Socket? _listener;
    private Task? _acceptTask;
    private int _clientSequence;
    private int _stopping;
    private volatile bool _running;
    private bool _started;

    public SocketGatewayServer(
        SocketGatewayConfiguration settings,
        Func<LegacyMessage, CancellationToken, ValueTask> onMessage,
        Action<SocketLogLevel, string> log)
    {
        _settings = settings.Copy();
        _settings.Validate();
        _onMessage = onMessage;
        _log = log;
        _slotUsed = new bool[_settings.MaxClients];
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_listener is not null)
            throw new InvalidOperationException("外设服务器已启动。");

        var address = IPAddress.Parse(_settings.ListenIp.Trim());
        var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            listener.Bind(new IPEndPoint(address, _settings.ListenPort));
            listener.Listen(_settings.MaxClients);
            _listener = listener;
            _started = true;
            _running = true;
            _acceptTask = Task.Run(() => AcceptLoopAsync(listener, _stop.Token));
        }
        catch
        {
            listener.Dispose();
            _listener = null;
            _started = false;
            _running = false;
            throw;
        }

        _log(SocketLogLevel.Info, $"外设服务器已启动，监听 {address}:{_settings.ListenPort}，最大客户端数 {_settings.MaxClients}。");
        return Task.CompletedTask;
    }

    public async Task<int> SendOrderAsync(OrderInfoMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!_running)
            throw new InvalidOperationException("外设服务器未运行。");

        var payload = NrbfCodec.EncodeOrderInfo(message);
        if (payload.Length > 2048)
            _log(SocketLogLevel.Warn, $"待发送消息长度 {payload.Length} 字节超过旧客户端 2048 字节接收缓冲，旧客户端可能无法解析。");

        await _sendGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var sessions = _clients.Values.OrderBy(session => session.Slot).ToArray();
            var sent = 0;
            foreach (var session in sessions)
            {
                if (await SendPayloadAsync(session, payload, cancellationToken).ConfigureAwait(false))
                    sent++;
            }
            return sent;
        }
        finally
        {
            _sendGate.Release();
        }
    }

    public SocketServerStatus GetStatus()
    {
        var clients = _clients.Values
            .OrderBy(client => client.Slot)
            .Select(client => new SocketClientInfo(
                client.Slot,
                client.RemoteAddress,
                client.ConnectedAt,
                ToLocalTime(client.LastActivityTicks),
                Interlocked.Read(ref client.BytesReceived),
                Interlocked.Read(ref client.BytesSent)))
            .ToArray();

        return new SocketServerStatus(
            _running,
            _settings.ListenIp,
            _settings.ListenPort,
            _settings.MaxClients,
            clients);
    }

    public async Task StopAsync()
    {
        if (Interlocked.Exchange(ref _stopping, 1) != 0)
        {
            await _stopped.Task.ConfigureAwait(false);
            return;
        }

        try
        {
            _running = false;
            _stop.Cancel();
            try { _listener?.Dispose(); } catch { }
            _listener = null;

            var sessions = _clients.Values.ToArray();
            foreach (var session in sessions)
                CloseSession(session);

            if (_acceptTask is not null)
            {
                try { await _acceptTask.ConfigureAwait(false); }
                catch { }
            }

            Task[] tasks;
            lock (_clientTasks)
                tasks = _clientTasks.Values.ToArray();
            if (tasks.Length > 0)
            {
                try { await Task.WhenAll(tasks).ConfigureAwait(false); }
                catch { }
            }

            if (_started)
                _log(SocketLogLevel.Info, "外设服务器已停止。");
        }
        finally
        {
            _stopped.TrySetResult();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
    }

    private async Task AcceptLoopAsync(Socket listener, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            Socket accepted;
            try
            {
                accepted = await listener.AcceptAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException) when (Volatile.Read(ref _stopping) != 0 || cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (SocketException ex)
            {
                _log(SocketLogLevel.Warn, $"接受客户端连接失败：{ex.Message}");
                continue;
            }

            try { accepted.NoDelay = true; } catch { }

            var remote = SafeRemoteAddress(accepted);
            var slot = TryAcquireSlot();
            if (slot is null)
            {
                _log(SocketLogLevel.Warn, $"Socket 服务器连接已满，已拒绝 {remote}。");
                try { accepted.Dispose(); } catch { }
                continue;
            }

            var id = Interlocked.Increment(ref _clientSequence);
            var session = new ClientSession(id, slot.Value, accepted, remote, DateTimeOffset.Now);
            _clients[id] = session;
            _log(SocketLogLevel.Info, $"客户端已连接：{remote}（槽位 {slot.Value}）。");
            var task = Task.Run(() => ClientLoopAsync(session, cancellationToken), CancellationToken.None);
            session.Task = task;
            lock (_clientTasks)
                _clientTasks[id] = task;
        }
    }

    private async Task ClientLoopAsync(ClientSession session, CancellationToken cancellationToken)
    {
        var readBuffer = new byte[4096];
        var accumulated = new byte[4096];
        var accumulatedCount = 0;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var read = await session.Socket.ReceiveAsync(readBuffer.AsMemory(), SocketFlags.None, cancellationToken)
                    .ConfigureAwait(false);
                if (read == 0)
                    break;

                session.Touch(DateTime.UtcNow.Ticks);
                Interlocked.Add(ref session.BytesReceived, read);

                if (accumulatedCount + read > NrbfCodec.MaxMessageBytes)
                {
                    _log(SocketLogLevel.Warn, $"客户端 {session.RemoteAddress} 发送的数据超过最大报文长度，已断开连接。");
                    break;
                }

                if (accumulatedCount + read > accumulated.Length)
                {
                    var newSize = Math.Min(
                        NrbfCodec.MaxMessageBytes,
                        Math.Max(accumulated.Length * 2, accumulatedCount + read));
                    Array.Resize(ref accumulated, newSize);
                }

                Buffer.BlockCopy(readBuffer, 0, accumulated, accumulatedCount, read);
                accumulatedCount += read;

                var close = false;
                while (accumulatedCount > 0)
                {
                    var result = NrbfCodec.TryDecode(accumulated, accumulatedCount, out var consumed, out var message, out var error);
                    if (result == NrbfDecodeResult.Incomplete)
                        break;

                    if (result == NrbfDecodeResult.Invalid)
                    {
                        _log(SocketLogLevel.Warn, $"客户端 {session.RemoteAddress} 发送的数据无效：{error}");
                        close = true;
                        break;
                    }

                    if (consumed <= 0 || consumed > accumulatedCount)
                    {
                        close = true;
                        break;
                    }

                    if (consumed < accumulatedCount)
                        Buffer.BlockCopy(accumulated, consumed, accumulated, 0, accumulatedCount - consumed);
                    accumulatedCount -= consumed;

                    if (message is null)
                        continue;

                    try
                    {
                        await _onMessage(message, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }
                    catch (Exception ex)
                    {
                        _log(SocketLogLevel.Error, $"处理客户端 {session.RemoteAddress} 消息异常：{ex.Message}");
                    }
                }

                if (close)
                    break;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        catch (SocketException ex)
        {
            if (Volatile.Read(ref _stopping) == 0)
                _log(SocketLogLevel.Warn, $"客户端 {session.RemoteAddress} 连接异常：{ex.Message}");
        }
        catch (Exception ex)
        {
            _log(SocketLogLevel.Error, $"客户端 {session.RemoteAddress} 处理异常：{ex.Message}");
        }
        finally
        {
            RemoveClient(session);
        }
    }

    private async Task<bool> SendPayloadAsync(ClientSession session, byte[] payload, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            var offset = 0;
            while (offset < payload.Length)
            {
                var sent = await session.Socket.SendAsync(payload.AsMemory(offset), SocketFlags.None, timeout.Token)
                    .ConfigureAwait(false);
                if (sent <= 0)
                    throw new SocketException((int)SocketError.ConnectionReset);
                offset += sent;
            }

            Interlocked.Add(ref session.BytesSent, payload.Length);
            session.Touch(DateTime.UtcNow.Ticks);
            return true;
        }
        catch (OperationCanceledException)
        {
            if (Volatile.Read(ref _stopping) == 0)
                _log(SocketLogLevel.Warn, $"向客户端 {session.RemoteAddress} 发送数据超时。");
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception ex) when (ex is SocketException or IOException)
        {
            if (Volatile.Read(ref _stopping) == 0)
                _log(SocketLogLevel.Warn, $"向客户端 {session.RemoteAddress} 发送数据失败：{ex.Message}");
        }

        CloseSession(session);
        return false;
    }

    private void CloseSession(ClientSession session)
    {
        try { session.Socket.Shutdown(SocketShutdown.Both); } catch { }
        try { session.Socket.Dispose(); } catch { }
    }

    private void RemoveClient(ClientSession session)
    {
        if (!_clients.TryRemove(session.Id, out _))
            return;

        lock (_slotGate)
        {
            if (session.Slot >= 0 && session.Slot < _slotUsed.Length)
                _slotUsed[session.Slot] = false;
        }

        lock (_clientTasks)
            _clientTasks.Remove(session.Id);

        try { session.Socket.Dispose(); } catch { }
        _log(SocketLogLevel.Info, $"客户端已断开：{session.RemoteAddress}（槽位 {session.Slot}）。");
    }

    private int? TryAcquireSlot()
    {
        lock (_slotGate)
        {
            for (var index = 0; index < _slotUsed.Length; index++)
            {
                if (_slotUsed[index])
                    continue;
                _slotUsed[index] = true;
                return index;
            }
            return null;
        }
    }

    private static string SafeRemoteAddress(Socket socket)
    {
        try
        {
            return socket.RemoteEndPoint?.ToString() ?? "未知";
        }
        catch
        {
            return "未知";
        }
    }

    private static DateTimeOffset ToLocalTime(long utcTicks) =>
        new DateTimeOffset(new DateTime(utcTicks, DateTimeKind.Utc)).ToLocalTime();

    private sealed class ClientSession
    {
        private long _lastActivityTicks;

        public ClientSession(int id, int slot, Socket socket, string remoteAddress, DateTimeOffset connectedAt)
        {
            Id = id;
            Slot = slot;
            Socket = socket;
            RemoteAddress = remoteAddress;
            ConnectedAt = connectedAt;
            _lastActivityTicks = DateTime.UtcNow.Ticks;
        }

        public int Id { get; }
        public int Slot { get; }
        public Socket Socket { get; }
        public string RemoteAddress { get; }
        public DateTimeOffset ConnectedAt { get; }
        public long LastActivityTicks => Interlocked.Read(ref _lastActivityTicks);
        public long BytesReceived;
        public long BytesSent;
        public Task? Task { get; set; }

        public void Touch(long utcTicks) => Interlocked.Exchange(ref _lastActivityTicks, utcTicks);
    }
}
