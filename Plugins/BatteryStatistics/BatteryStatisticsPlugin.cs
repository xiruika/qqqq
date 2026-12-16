using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Contracts;
using Contracts.Messaging;
using Contracts.Messages;

namespace Plugins.BatteryStatistics;

public sealed class BatteryStatisticsPlugin : IPlugin, IPluginViewProvider
{
    private IPluginContext? _context;
    private StatisticsStore? _store;
    private StatisticsViewModel? _viewModel;
    private IPluginSubscription? _subscription;
    private CancellationTokenSource? _runCancellation;
    private readonly object _lifecycleGate = new();

    public async Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _context = context;
        _store = await Task.Run(
            () => new StatisticsStore(context.DataDirectory, ReportDiagnostic),
            cancellationToken).ConfigureAwait(false);
        _viewModel = new StatisticsViewModel(_store);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var context = _context ?? throw new InvalidOperationException("插件尚未初始化。");

        lock (_lifecycleGate)
        {
            if (_subscription is not null)
                return Task.CompletedTask;

            var runCancellation = new CancellationTokenSource();
            _runCancellation = runCancellation;
            var runToken = runCancellation.Token;
            _subscription = context.Runtime.Bus.Subscribe<CellExitMessage>(
                (message, messageContext, token) =>
                    HandleCellExitAsync(message, messageContext, token, runToken),
                new BusSubscriptionOptions { Overflow = BusOverflowPolicy.Wait });
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        IPluginSubscription? subscription;
        CancellationTokenSource? runCancellation;
        lock (_lifecycleGate)
        {
            subscription = _subscription;
            runCancellation = _runCancellation;
            _subscription = null;
            _runCancellation = null;
        }

        runCancellation?.Cancel();
        try
        {
            if (subscription is not null)
                await subscription.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            runCancellation?.Dispose();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
    }

    public FrameworkElement CreateView()
    {
        return new Views.BatteryStatisticsView { DataContext = _viewModel };
    }

    private async ValueTask HandleCellExitAsync(
        CellExitMessage message,
        MessageContext messageContext,
        CancellationToken messageCancellation,
        CancellationToken runCancellation)
    {
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            messageCancellation, runCancellation);
        var cancellationToken = linkedCancellation.Token;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var context = _context;
            var store = _store;
            if (context is null || store is null)
                return;

            var archivePath = await Task.Run(
                () => FindArchive(context.DataDirectory, message),
                cancellationToken).ConfigureAwait(false);

            var archive = await Task.Run(
                () => CellArchiveReader.Read(archivePath),
                cancellationToken).ConfigureAwait(false);

            var record = new StatisticsRecord(
                message.RequestId,
                message.OccurredAt,
                archive.Station,
                message.Barcode,
                archive.IsNg);

            var added = await Task.Run(() => store.Append(record), cancellationToken)
                .ConfigureAwait(false);
            if (added)
                _viewModel?.NotifyArchiveAdded(record);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopping the plugin cancels any in-flight archive processing.
        }
        catch (Exception exception)
        {
            _context?.Logger.Error(
                $"电芯产量统计跳过请求 {message.RequestId:N} 的归档数据。",
                exception);
        }
    }

    private static string FindArchive(string dataDirectory, CellExitMessage message)
    {
        if (!string.IsNullOrWhiteSpace(message.ArchivePath))
            return message.ArchivePath;

        var pluginsDirectory = Path.GetDirectoryName(Path.GetDirectoryName(dataDirectory));
        if (string.IsNullOrWhiteSpace(pluginsDirectory))
            throw new InvalidDataException("无法确定 Plugins 根目录。");

        var localDate = message.OccurredAt.ToLocalTime()
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var archiveDirectory = Path.Combine(
            pluginsDirectory,
            "PLC",
            "data",
            "production",
            localDate,
            "电芯数据");
        if (!Directory.Exists(archiveDirectory))
            throw new FileNotFoundException($"未找到电芯归档目录：{archiveDirectory}");

        var expectedName = $"_{message.RequestId:N}.csv";
        var matches = Directory.EnumerateFiles(
                archiveDirectory,
                "*" + expectedName,
                SearchOption.TopDirectoryOnly)
            .Where(path => Path.GetFileName(path)
                .EndsWith(expectedName, StringComparison.OrdinalIgnoreCase))
            .Take(2)
            .ToArray();

        if (matches.Length != 1)
            throw new InvalidDataException(
                matches.Length == 0
                    ? $"未找到请求 {message.RequestId:N} 对应的电芯归档。"
                    : $"请求 {message.RequestId:N} 对应多个电芯归档。");

        return matches[0];
    }

    private void ReportDiagnostic(string message, Exception? exception)
    {
        var logger = _context?.Logger;
        if (logger is null)
            return;

        if (exception is null)
            logger.Warn(message);
        else
            logger.Error(message, exception);
    }
}
