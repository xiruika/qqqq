using System.IO;
using System.Windows;
using Contracts;
using Plugins.MES.Configuration;
using Plugins.MES.Models;
using Plugins.MES.Services;
using Plugins.MES.ViewModels;
using Plugins.MES.Views;

namespace Plugins.MES;

public sealed class MesPlugin : IPlugin, IPluginViewProvider
{
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private IPluginContext? _context;
    private MesConfiguration _configuration = new();
    private MesService? _service;
    private MesApiService? _api;
    private MesMessageIntegration? _integration;
    private MesPeriodicTasks? _periodic;
    private MesView? _view;
    private MesViewModel? _viewModel;
    private string? _configurationNotice;

    private string SettingsFile => Path.Combine(_context!.DataDirectory, "mes.json");

    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _context = context;
        Directory.CreateDirectory(context.DataDirectory);

        var (configuration, notice) = LoadConfiguration();
        Volatile.Write(ref _configuration, configuration);
        _configurationNotice = notice;
        _viewModel = new MesViewModel(this, configuration.Copy(), notice);

        if (notice is not null)
            context.Logger.Warn(notice);
        context.Logger.Info("MES 插件初始化完成。");
        return Task.CompletedTask;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_service is not null)
                return;

            var context = _context ?? throw new InvalidOperationException("MES 插件尚未初始化。");
            var configuration = Volatile.Read(ref _configuration);
            var service = new MesService(context.Logger);
            try
            {
                await service.StartAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await service.DisposeAsync().ConfigureAwait(false);
                throw;
            }

            var api = new MesApiService(service, () => Volatile.Read(ref _configuration));
            var processData = new MesProcessDataStore();
            var integration = new MesMessageIntegration(
                context.Runtime.Bus,
                api,
                () => Volatile.Read(ref _configuration),
                processData,
                context.Logger);
            var periodic = new MesPeriodicTasks(
                api,
                () => Volatile.Read(ref _configuration),
                () => service.IsConnected,
                processData,
                context.Logger);
            try
            {
                integration.Start();
                periodic.Start();
            }
            catch
            {
                await periodic.DisposeAsync().ConfigureAwait(false);
                await integration.DisposeAsync().ConfigureAwait(false);
                await service.DisposeAsync().ConfigureAwait(false);
                throw;
            }

            _service = service;
            _api = api;
            _integration = integration;
            _periodic = periodic;

            if (!configuration.Enabled)
            {
                context.Logger.Info("MES 插件已按配置禁用，仅保留配置界面。");
                return;
            }

            var missing = configuration.GetMissingFields();
            if (missing.Count > 0)
            {
                context.Logger.Warn(
                    "MES 插件已启动，但配置不完整，缺少：" + string.Join("、", missing) + "。");
            }
            else
            {
                context.Logger.Info(
                    $"MES 插件已启动，服务地址：{configuration.BaseUrl.Trim()}，" +
                    $"超时：{configuration.TimeoutMs} ms。");
            }

            if (configuration.DebugMode)
                context.Logger.Debug("MES 调试模式已开启。");
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var integration = Interlocked.Exchange(ref _integration, null);
            var periodic = Interlocked.Exchange(ref _periodic, null);
            var service = Interlocked.Exchange(ref _service, null);
            _api = null;
            _view = null;
            _viewModel = null;
            if (periodic is not null)
                await periodic.DisposeAsync().ConfigureAwait(false);
            if (integration is not null)
                await integration.DisposeAsync().ConfigureAwait(false);
            if (service is null)
                return;

            await service.StopAsync().ConfigureAwait(false);
            _context?.Logger.Info("MES 插件已停止。");
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
        _periodic = null;
        _integration = null;
        _api = null;
        _view = null;
        _viewModel = null;
        _context = null;
    }

    public FrameworkElement CreateView()
    {
        _view ??= new MesView
        {
            DataContext = _viewModel ??= new MesViewModel(
                this,
                Volatile.Read(ref _configuration).Copy(),
                _configurationNotice)
        };
        return _view;
    }

    internal void SaveConfiguration(MesConfiguration configuration)
    {
        var context = _context ?? throw new InvalidOperationException("MES 插件尚未初始化。");
        var candidate = configuration.Copy();
        candidate.Validate(requireCredentials: true);
        candidate.Save(SettingsFile);
        Volatile.Write(ref _configuration, candidate);
        _configurationNotice = null;
        context.Logger.Info(
            $"MES 配置已保存（启用：{candidate.Enabled}，调试模式：{candidate.DebugMode}，" +
            $"超时：{candidate.TimeoutMs} ms）。");
    }

    internal (MesConfiguration Configuration, string? Notice) ReloadConfiguration()
    {
        var (configuration, notice) = LoadConfiguration();
        Volatile.Write(ref _configuration, configuration);
        _configurationNotice = notice;
        if (_context is not null)
        {
            if (notice is not null)
                _context.Logger.Warn(notice);
            else
                _context.Logger.Info("MES 配置已重新加载。");
        }

        return (configuration.Copy(), notice);
    }

    internal async Task<MesConnectionTestResult> TestConnectionAsync(
        MesConfiguration configuration,
        CancellationToken cancellationToken)
    {
        configuration.Validate(requireCredentials: false);
        var service = Volatile.Read(ref _service)
            ?? throw new InvalidOperationException("MES 插件尚未启动。");
        return await service.CheckConnectionAsync(configuration, cancellationToken)
            .ConfigureAwait(false);
    }

    internal bool DebugModeEnabled => Volatile.Read(ref _configuration).DebugMode;

    internal MesApiService Api =>
        _api ?? throw new InvalidOperationException("MES 插件尚未启动。");

    internal Task<MesHttpResult<TResponse>> PostJsonAsync<TRequest, TResponse>(
        string interfaceName,
        TRequest request,
        CancellationToken cancellationToken = default)
    {
        var service = Volatile.Read(ref _service)
            ?? throw new InvalidOperationException("MES 插件尚未启动。");
        var configuration = Volatile.Read(ref _configuration).Copy();
        return service.PostJsonAsync<TRequest, TResponse>(
            interfaceName, request, configuration, cancellationToken);
    }

    private (MesConfiguration Configuration, string? Notice) LoadConfiguration()
    {
        if (!File.Exists(SettingsFile))
        {
            return (
                new MesConfiguration(),
                $"未找到 MES 配置文件，请填写配置并保存。配置文件位置：{SettingsFile}");
        }

        MesConfiguration configuration;
        try
        {
            configuration = MesConfiguration.Load(SettingsFile);
        }
        catch (Exception exception)
        {
            return (
                new MesConfiguration(),
                $"MES 配置文件读取失败：{exception.Message}。请检查或重新保存配置。配置文件位置：{SettingsFile}");
        }

        var missing = configuration.GetMissingFields();
        return missing.Count > 0
            ? (configuration, "MES 配置不完整，请填写：" + string.Join("、", missing) + "。")
            : (configuration, null);
    }
}
