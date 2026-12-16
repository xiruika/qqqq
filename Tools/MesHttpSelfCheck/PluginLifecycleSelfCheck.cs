using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using Contracts;
using Contracts.Messaging;
using Plugins.MES.Configuration;

internal static class PluginLifecycleSelfCheck
{
    public static async Task RunAllAsync(List<string> failures)
    {
        var tempRoot = Path.Combine(
            Path.GetTempPath(),
            "opencode-mes-lifecycle-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        PluginLoadContext? loadContext = null;
        try
        {
            var pluginDirectory = FindMesPluginDirectory();
            var manifestPath = Path.Combine(pluginDirectory, "MES.json");
            Check(failures, File.Exists(manifestPath), "MES 插件清单 MES.json 未部署。");
            Check(failures, File.Exists(Path.Combine(pluginDirectory, "MES.dll")), "MES 插件程序集 MES.dll 未部署。");

            using (var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath)))
            {
                var root = manifest.RootElement;
                Check(failures, root.GetProperty("id").GetString() == "com.datacollection.mes",
                    "MES 插件清单 id 不正确。");
                Check(failures, root.GetProperty("entryAssembly").GetString() == "MES.dll",
                    "MES 插件清单 entryAssembly 不正确。");
                Check(failures, root.GetProperty("entryType").GetString() == "Plugins.MES.MesPlugin",
                    "MES 插件清单 entryType 不正确。");
            }

            loadContext = new PluginLoadContext(pluginDirectory);
            var assembly = loadContext.LoadFromAssemblyPath(Path.Combine(pluginDirectory, "MES.dll"));
            var pluginType = assembly.GetType("Plugins.MES.MesPlugin", throwOnError: true)!;
            Check(failures, typeof(IPlugin).IsAssignableFrom(pluginType),
                "MES 插件入口类型未实现 IPlugin。");
            Check(failures, pluginType.GetConstructor(Type.EmptyTypes) is not null,
                "MES 插件入口类型缺少公共无参构造函数。");

            await TestMissingAndBrokenConfigurationAsync(failures, pluginType, pluginDirectory, tempRoot);
            await TestDisabledConfigurationSendsNoHttpAsync(failures, pluginType, pluginDirectory, tempRoot);
            await TestEnabledHeartbeatAndStopAsync(failures, pluginType, pluginDirectory, tempRoot);
            await TestNetworkFailureDoesNotBreakLifecycleAsync(failures, pluginType, pluginDirectory, tempRoot);
        }
        finally
        {
            loadContext?.Unload();
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private static async Task TestMissingAndBrokenConfigurationAsync(
        List<string> failures,
        Type pluginType,
        string pluginDirectory,
        string tempRoot)
    {
        var missing = CreateHarness(pluginType, pluginDirectory, Path.Combine(tempRoot, "missing"));
        await missing.InitializeAsync();
        await missing.StartAsync();
        Check(failures,
            missing.Logger.Messages.Any(message => message.Contains("未找到 MES 配置文件")),
            "MES 配置缺失时未给出明确提示。");
        Check(failures,
            missing.Logger.Messages.Any(message => message.Contains("配置不完整")),
            "MES 配置缺失启动时未提示配置不完整。");
        await missing.StopAndDisposeAsync();

        var brokenDirectory = Path.Combine(tempRoot, "broken");
        Directory.CreateDirectory(brokenDirectory);
        await File.WriteAllTextAsync(Path.Combine(brokenDirectory, "mes.json"), "{not-json");
        var broken = CreateHarness(pluginType, pluginDirectory, brokenDirectory);
        await broken.InitializeAsync();
        await broken.StartAsync();
        Check(failures,
            broken.Logger.Messages.Any(message => message.Contains("MES 配置文件读取失败")),
            "MES 配置文件损坏时未给出明确提示，插件未能保持可配置状态。");
        await broken.StopAndDisposeAsync();

        var incompleteDirectory = Path.Combine(tempRoot, "incomplete");
        Directory.CreateDirectory(incompleteDirectory);
        await File.WriteAllTextAsync(Path.Combine(incompleteDirectory, "mes.json"),
            """{"Version":1,"BaseUrl":"http://127.0.0.1:9000","Enabled":true,"HeartbeatEnabled":true,"HeartbeatIntervalMs":150,"ProcessDataUploadEnabled":false,"TimeoutMs":500}""");
        var incomplete = CreateHarness(pluginType, pluginDirectory, incompleteDirectory);
        await incomplete.InitializeAsync();
        await incomplete.StartAsync();
        Check(failures,
            incomplete.Logger.Messages.Any(message => message.Contains("MES 配置不完整")),
            "MES 配置缺少账号密码时未提示缺少字段。");
        await incomplete.StopAndDisposeAsync();
    }

    private static async Task TestDisabledConfigurationSendsNoHttpAsync(
        List<string> failures,
        Type pluginType,
        string pluginDirectory,
        string tempRoot)
    {
        await using var server = new LoopbackHttpServer();
        var dataDirectory = Path.Combine(tempRoot, "disabled");
        WriteConfiguration(dataDirectory, new MesConfiguration
        {
            BaseUrl = server.BaseUrl,
            EquipPcId = "test-pc",
            EquipPcPassword = "Secret!Pass123",
            EquipCode = "EQ-01",
            Enabled = false,
            HeartbeatEnabled = true,
            HeartbeatIntervalMs = 150,
            ProcessDataUploadEnabled = true,
            ProcessDataUploadIntervalMs = 150,
            TimeoutMs = 500
        });

        var harness = CreateHarness(pluginType, pluginDirectory, dataDirectory);
        await harness.InitializeAsync();
        await harness.StartAsync();
        try
        {
            await harness.Bus.PublishAsync(new Contracts.Messages.EquipmentStateMessage(
                Guid.NewGuid(), 2, DateTimeOffset.Now));
            await Task.Delay(500);
            Check(failures, server.RequestCount == 0,
                $"MES 配置禁用时仍发送了 {server.RequestCount} 个 HTTP 请求。");
        }
        finally
        {
            await harness.StopAndDisposeAsync();
        }
    }

    private static async Task TestEnabledHeartbeatAndStopAsync(
        List<string> failures,
        Type pluginType,
        string pluginDirectory,
        string tempRoot)
    {
        await using var server = new LoopbackHttpServer();
        var dataDirectory = Path.Combine(tempRoot, "enabled");
        WriteConfiguration(dataDirectory, new MesConfiguration
        {
            BaseUrl = server.BaseUrl,
            EquipPcId = "test-pc",
            EquipPcPassword = "Secret!Pass123",
            EquipCode = "EQ-01",
            Enabled = true,
            HeartbeatEnabled = true,
            HeartbeatIntervalMs = 150,
            ProcessDataUploadEnabled = false,
            TimeoutMs = 1000
        });

        var harness = CreateHarness(pluginType, pluginDirectory, dataDirectory);
        await harness.InitializeAsync();
        await harness.StartAsync();
        try
        {
            await WaitUntilAsync(() => server.RequestCount >= 1, "MES 插件启动后未发送 Heartbeat。", 3000);
            var request = server.Requests.First();
            Check(failures, request.RequestLine.StartsWith("POST /api/Heartbeat ", StringComparison.Ordinal),
                "MES 插件 Heartbeat 请求行错误：" + request.RequestLine);
            using var body = JsonDocument.Parse(request.Body);
            var root = body.RootElement;
            Check(failures,
                root.GetProperty("EquipPC_ID").GetString() == "test-pc" &&
                root.GetProperty("EquipPC_Password").GetString() == "Secret!Pass123" &&
                root.GetProperty("Equip_Code").GetString() == "EQ-01" &&
                root.GetProperty("Is_Online").ValueKind is JsonValueKind.True or JsonValueKind.False &&
                DateTime.TryParseExact(root.GetProperty("Upload_Time").GetString(),
                    "yyyy/MM/dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out _),
                "MES 插件 Heartbeat 请求正文错误。");
            Check(failures, harness.Bus.SubscriptionCount == 4,
                $"MES 插件启动后订阅数量不正确：{harness.Bus.SubscriptionCount}。");

            await harness.Plugin.StopAsync(CancellationToken.None);
            Check(failures, harness.Bus.SubscriptionCount == 0, "MES 插件停止后消息订阅未释放。");
            var countAfterStop = server.RequestCount;
            await Task.Delay(450);
            Check(failures, server.RequestCount == countAfterStop, "MES 插件停止后周期任务仍在发送请求。");
        }
        finally
        {
            await harness.DisposeAsync();
        }
    }

    private static async Task TestNetworkFailureDoesNotBreakLifecycleAsync(
        List<string> failures,
        Type pluginType,
        string pluginDirectory,
        string tempRoot)
    {
        var port = GetUnusedPort();
        var dataDirectory = Path.Combine(tempRoot, "offline");
        WriteConfiguration(dataDirectory, new MesConfiguration
        {
            BaseUrl = $"http://127.0.0.1:{port}/",
            EquipPcId = "test-pc",
            EquipPcPassword = "Secret!Pass123",
            EquipCode = "EQ-01",
            Enabled = true,
            HeartbeatEnabled = true,
            HeartbeatIntervalMs = 100,
            ProcessDataUploadEnabled = false,
            TimeoutMs = 200
        });

        var harness = CreateHarness(pluginType, pluginDirectory, dataDirectory);
        await harness.InitializeAsync();
        await harness.StartAsync();
        var otherPluginMessages = 0;
        try
        {
            await using var otherSubscription = harness.Bus.Subscribe<Contracts.Messages.EquipmentStateMessage>(
                (_, _, _) =>
                {
                    Interlocked.Increment(ref otherPluginMessages);
                    return ValueTask.CompletedTask;
                });
            await harness.Bus.PublishAsync(new Contracts.Messages.EquipmentStateMessage(
                Guid.NewGuid(), 2, DateTimeOffset.Now));
            await WaitUntilAsync(
                () => harness.Logger.Messages.Any(message => message.Contains("Heartbeat") && message.Contains("失败")) &&
                      harness.Logger.Messages.Any(message => message.Contains("StateAndStopReasonUpload") && message.Contains("失败")),
                "MES 服务不可用时未记录调用失败日志。",
                5000);
            Check(failures, harness.Logger.Errors.Count == 0,
                "MES 服务不可用被当作未处理异常：" + string.Join("；", harness.Logger.Errors));
            Check(failures, Volatile.Read(ref otherPluginMessages) == 1,
                "MES 服务不可用时影响了其他插件的消息订阅。");

            var stopwatch = Stopwatch.StartNew();
            await harness.Plugin.StopAsync(CancellationToken.None);
            stopwatch.Stop();
            Check(failures, stopwatch.ElapsedMilliseconds < 2000,
                $"MES 服务不可用时插件停止耗时过长：{stopwatch.ElapsedMilliseconds} ms。");
            Check(failures, harness.Bus.SubscriptionCount == 1,
                $"MES 服务不可用时插件停止后订阅数量不正确：{harness.Bus.SubscriptionCount}。");
            await harness.Bus.PublishAsync(new Contracts.Messages.EquipmentStateMessage(
                Guid.NewGuid(), 3, DateTimeOffset.Now));
            Check(failures, Volatile.Read(ref otherPluginMessages) == 2,
                "MES 插件停止后其他插件的消息处理受到影响。");
        }
        finally
        {
            await harness.DisposeAsync();
        }
    }

    private static Harness CreateHarness(Type pluginType, string pluginDirectory, string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);
        var plugin = (IPlugin)Activator.CreateInstance(pluginType)!;
        return new Harness(plugin, pluginDirectory, dataDirectory);
    }

    private static void WriteConfiguration(string dataDirectory, MesConfiguration configuration)
    {
        Directory.CreateDirectory(dataDirectory);
        configuration.Save(Path.Combine(dataDirectory, "mes.json"));
    }

    private static int GetUnusedPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static string FindMesPluginDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null &&
               !File.Exists(Path.Combine(directory.FullName, "DataCollectionSystem.slnx")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
            throw new InvalidOperationException("找不到仓库根目录 DataCollectionSystem.slnx。");

        var configuration = new DirectoryInfo(
            AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
            .Parent?.Name ?? "Debug";
        var deployed = Path.Combine(
            directory.FullName,
            "DataCollectionSystem",
            "bin",
            configuration,
            "net10.0-windows",
            "Plugins",
            "MES");
        if (File.Exists(Path.Combine(deployed, "MES.dll")))
            return deployed;

        var projectOutput = Path.Combine(
            directory.FullName, "Plugins", "MES", "bin", configuration, "net10.0-windows");
        if (File.Exists(Path.Combine(projectOutput, "MES.dll")))
            return projectOutput;

        throw new FileNotFoundException("找不到已构建的 MES 插件输出目录。", deployed);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string error, int timeoutMs = 2000)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition())
        {
            if (stopwatch.ElapsedMilliseconds > timeoutMs)
                throw new TimeoutException(error);
            await Task.Delay(20);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            Program.Failures.Add(message);
    }

    private static void Check(List<string> failures, bool condition, string message)
    {
        if (!condition)
            failures.Add(message);
    }

    private sealed class Harness : IAsyncDisposable
    {
        private readonly FakeContext _context;
        private bool _disposed;

        public Harness(IPlugin plugin, string pluginDirectory, string dataDirectory)
        {
            Plugin = plugin;
            Logger = new MessageIntegrationSelfCheck.TestLogger();
            Bus = new MessageIntegrationSelfCheck.FakeBus();
            _context = new FakeContext(
                "com.datacollection.mes",
                pluginDirectory,
                dataDirectory,
                Logger,
                new FakeRuntime(Bus));
        }

        public IPlugin Plugin { get; }
        public MessageIntegrationSelfCheck.TestLogger Logger { get; }
        public MessageIntegrationSelfCheck.FakeBus Bus { get; }

        public Task InitializeAsync() => Plugin.InitializeAsync(_context, CancellationToken.None);

        public Task StartAsync() => Plugin.StartAsync(CancellationToken.None);

        public async Task StopAndDisposeAsync()
        {
            await Plugin.StopAsync(CancellationToken.None);
            await DisposeAsync();
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
                return;
            _disposed = true;
            try { await Plugin.DisposeAsync(); } catch { }
        }
    }

    private sealed class FakeRuntime(IPluginBus bus) : IPluginRuntime
    {
        public IPluginBus Bus { get; } = bus;
    }

    private sealed class FakeContext(
        string pluginId,
        string pluginDirectory,
        string dataDirectory,
        IPluginLogger logger,
        IPluginRuntime runtime) : IPluginContext
    {
        public string PluginId { get; } = pluginId;
        public string PluginDirectory { get; } = pluginDirectory;
        public string DataDirectory { get; } = dataDirectory;
        public IPluginLogger Logger { get; } = logger;
        public IPluginRuntime Runtime { get; } = runtime;
    }

    private sealed class PluginLoadContext(string pluginDirectory)
        : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name is "Contracts" or "DataCollectionSystem")
                return null;

            var candidate = Path.Combine(pluginDirectory, assemblyName.Name + ".dll");
            return File.Exists(candidate) ? LoadFromAssemblyPath(candidate) : null;
        }
    }

    private sealed record CapturedHttpRequest(string RequestLine, string Body);

    private sealed class LoopbackHttpServer : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _acceptLoop;
        private readonly ConcurrentQueue<CapturedHttpRequest> _requests = new();
        private int _requestCount;

        public LoopbackHttpServer()
        {
            _listener.Start();
            _acceptLoop = Task.Run(AcceptLoopAsync);
        }

        public string BaseUrl => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/";
        public int RequestCount => Volatile.Read(ref _requestCount);
        public IReadOnlyList<CapturedHttpRequest> Requests => _requests.ToArray();

        private async Task AcceptLoopAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    var client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
                    _ = Task.Run(() => HandleClientAsync(client), CancellationToken.None);
                }
                catch (OperationCanceledException) { break; }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) when (_stop.IsCancellationRequested) { break; }
            }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            try
            {
                using (client)
                using (var stream = client.GetStream())
                {
                    var buffer = new List<byte>();
                    var chunk = new byte[4096];
                    var headerEnd = -1;
                    while (headerEnd < 0)
                    {
                        var read = await stream.ReadAsync(chunk, _stop.Token).ConfigureAwait(false);
                        if (read == 0)
                            return;
                        for (var index = 0; index < read; index++)
                            buffer.Add(chunk[index]);
                        headerEnd = FindHeaderEnd(buffer);
                        if (buffer.Count > 64 * 1024)
                            return;
                    }

                    var headerText = Encoding.ASCII.GetString(buffer.ToArray(), 0, headerEnd);
                    var lines = headerText.Split("\r\n");
                    var contentLength = 0;
                    foreach (var line in lines.Skip(1))
                    {
                        var separator = line.IndexOf(':');
                        if (separator > 0 &&
                            line[..separator].Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase) &&
                            int.TryParse(line[(separator + 1)..].Trim(), out var length))
                        {
                            contentLength = length;
                        }
                    }

                    var bodyBytes = buffer.GetRange(headerEnd + 4, buffer.Count - headerEnd - 4);
                    while (bodyBytes.Count < contentLength)
                    {
                        var read = await stream.ReadAsync(chunk, _stop.Token).ConfigureAwait(false);
                        if (read == 0)
                            break;
                        for (var index = 0; index < read; index++)
                            bodyBytes.Add(chunk[index]);
                    }

                    var body = Encoding.UTF8.GetString(bodyBytes.Take(contentLength).ToArray());
                    _requests.Enqueue(new CapturedHttpRequest(lines[0], body));
                    Interlocked.Increment(ref _requestCount);

                    var payload = Encoding.UTF8.GetBytes("""{"Return_Code":"S","Msg":"成功"}""");
                    var header = Encoding.ASCII.GetBytes(
                        "HTTP/1.1 200 OK\r\n" +
                        "Content-Type: application/json; charset=utf-8\r\n" +
                        $"Content-Length: {payload.Length}\r\n" +
                        "Connection: close\r\n\r\n");
                    await stream.WriteAsync(header, _stop.Token).ConfigureAwait(false);
                    await stream.WriteAsync(payload, _stop.Token).ConfigureAwait(false);
                    await stream.FlushAsync(_stop.Token).ConfigureAwait(false);
                }
            }
            catch
            {
                // 测试服务器关闭或客户端取消请求时不视为失败。
            }
        }

        private static int FindHeaderEnd(List<byte> buffer)
        {
            for (var index = 0; index + 3 < buffer.Count; index++)
            {
                if (buffer[index] == 13 && buffer[index + 1] == 10 &&
                    buffer[index + 2] == 13 && buffer[index + 3] == 10)
                {
                    return index;
                }
            }

            return -1;
        }

        public async ValueTask DisposeAsync()
        {
            _stop.Cancel();
            _listener.Stop();
            try { await _acceptLoop.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
            catch { }
            _stop.Dispose();
        }
    }
}
