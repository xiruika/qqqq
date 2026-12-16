using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Plugins.BatteryStatistics;

internal sealed class StatisticsViewModel : INotifyPropertyChanged
{
    private static readonly string[] Stations = { "C", "D", "E" };
    private readonly StatisticsStore _store;
    private readonly Dispatcher _dispatcher;
    private DateTime? _selectedDate = StatisticsStore.GetProductionDate(DateTimeOffset.Now);
    private int _selectedShiftIndex;
    private int _refreshVersion;
    private int _totalCount;
    private int _goodCount;
    private int _ngCount;
    private DateTime? _appliedDate;
    private int _appliedShiftIndex;
    private bool _hasApplied;
    private string _totalText = "0";
    private string _goodText = "0";
    private string _ngText = "0";
    private string _yieldText = "0.00%";
    private string _statusText = "暂无归档记录";
    private bool _hasRecentRows;

    public StatisticsViewModel(StatisticsStore store)
    {
        _store = store;
        _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        StationRows = new ObservableCollection<StationStatisticsRow>(
            Stations.Select(station => new StationStatisticsRow(station)));
        RecentRows = new ObservableCollection<RecentStatisticsRow>();
        _ = RefreshAsync();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public DateTime? SelectedDate
    {
        get => _selectedDate;
        set
        {
            if (SetProperty(ref _selectedDate, value?.Date))
                _ = RefreshAsync();
        }
    }

    public int SelectedShiftIndex
    {
        get => _selectedShiftIndex;
        set
        {
            var normalized = value is >= 0 and <= 2 ? value : 0;
            if (SetProperty(ref _selectedShiftIndex, normalized))
                _ = RefreshAsync();
        }
    }

    public string TotalText
    {
        get => _totalText;
        private set => SetProperty(ref _totalText, value);
    }

    public string GoodText
    {
        get => _goodText;
        private set => SetProperty(ref _goodText, value);
    }

    public string NgText
    {
        get => _ngText;
        private set => SetProperty(ref _ngText, value);
    }

    public string YieldText
    {
        get => _yieldText;
        private set => SetProperty(ref _yieldText, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public bool HasRecentRows
    {
        get => _hasRecentRows;
        private set => SetProperty(ref _hasRecentRows, value);
    }

    public ObservableCollection<StationStatisticsRow> StationRows { get; }
    public ObservableCollection<RecentStatisticsRow> RecentRows { get; }

    public void NotifyArchiveAdded(StatisticsRecord record)
    {
        _ = _dispatcher.InvokeAsync(() =>
        {
            var date = SelectedDate?.Date;
            var shift = SelectedShiftIndex;
            if (date is null ||
                StatisticsStore.GetProductionDate(record.OccurredAt) != date ||
                !StatisticsStore.MatchesShift(record.OccurredAt, shift))
                return;

            if (!_hasApplied || _appliedDate != date || _appliedShiftIndex != shift)
            {
                _ = RefreshAsync();
                return;
            }

            Interlocked.Increment(ref _refreshVersion);
            ApplyAppended(record);
        });
    }

    private async Task RefreshAsync()
    {
        var version = Interlocked.Increment(ref _refreshVersion);
        var date = SelectedDate?.Date;
        var shift = SelectedShiftIndex;
        if (date is null)
        {
            await _dispatcher.InvokeAsync(() =>
            {
                if (version == Volatile.Read(ref _refreshVersion))
                    Apply(Array.Empty<StatisticsRecord>(), null, shift);
            });
            return;
        }

        StatisticsRecord[] records;
        try
        {
            records = await Task.Run(() => _store.Query(date.Value, shift).ToArray())
                .ConfigureAwait(false);
        }
        catch
        {
            records = Array.Empty<StatisticsRecord>();
        }

        await _dispatcher.InvokeAsync(() =>
        {
            if (version == Volatile.Read(ref _refreshVersion))
                Apply(records, date, shift);
        });
    }

    private void Apply(StatisticsRecord[] records, DateTime? date, int shift)
    {
        var grouped = records
            .GroupBy(record => record.Station)
            .ToDictionary(group => group.Key, group => group.ToArray());

        _totalCount = records.Length;
        _ngCount = records.Count(record => record.IsNg);
        _goodCount = _totalCount - _ngCount;
        _appliedDate = date;
        _appliedShiftIndex = shift;
        _hasApplied = true;
        TotalText = _totalCount.ToString();
        GoodText = _goodCount.ToString();
        NgText = _ngCount.ToString();
        YieldText = FormatYield(_goodCount, _totalCount);

        foreach (var row in StationRows)
        {
            grouped.TryGetValue(row.Station, out var stationRecords);
            stationRecords ??= Array.Empty<StatisticsRecord>();
            var stationTotal = stationRecords.Length;
            var stationNg = stationRecords.Count(record => record.IsNg);
            row.Update(stationTotal, stationTotal - stationNg, stationNg);
        }

        RecentRows.Clear();
        foreach (var record in records.Take(30))
        {
            RecentRows.Add(ToRecentRow(record));
        }

        HasRecentRows = RecentRows.Count > 0;
        StatusText = records.Length == 0
            ? "暂无归档记录"
            : $"最近归档时间：{records[0].OccurredAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
    }

    private void ApplyAppended(StatisticsRecord record)
    {
        _totalCount++;
        if (record.IsNg)
            _ngCount++;
        else
            _goodCount++;
        TotalText = _totalCount.ToString();
        GoodText = _goodCount.ToString();
        NgText = _ngCount.ToString();
        YieldText = FormatYield(_goodCount, _totalCount);

        var row = StationRows.FirstOrDefault(item => item.Station == record.Station);
        row?.Add(record.IsNg);

        var recent = ToRecentRow(record);
        var index = 0;
        while (index < RecentRows.Count && RecentRows[index].OccurredAt >= record.OccurredAt)
            index++;
        RecentRows.Insert(index, recent);
        if (RecentRows.Count > 30)
            RecentRows.RemoveAt(30);

        HasRecentRows = RecentRows.Count > 0;
        StatusText = $"最近归档时间：{RecentRows[0].OccurredAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
    }

    private static RecentStatisticsRow ToRecentRow(StatisticsRecord record) =>
        new(
            record.OccurredAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
            record.Station,
            record.Barcode,
            record.IsNg ? "NG" : "OK",
            record.IsNg,
            record.OccurredAt);

    private static string FormatYield(int good, int total)
    {
        var percentage = total == 0 ? 0 : (double)good / total * 100;
        return percentage.ToString("F2") + "%";
    }

    private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (Equals(field, value))
            return false;

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}

internal sealed class StationStatisticsRow : INotifyPropertyChanged
{
    private int _total;
    private int _good;
    private int _ng;
    private string _yieldText = "0.00%";

    public StationStatisticsRow(string station) => Station = station;

    public event PropertyChangedEventHandler? PropertyChanged;
    public string Station { get; }
    public int Total { get => _total; private set => SetProperty(ref _total, value); }
    public int Good { get => _good; private set => SetProperty(ref _good, value); }
    public int Ng { get => _ng; private set => SetProperty(ref _ng, value); }
    public string YieldText { get => _yieldText; private set => SetProperty(ref _yieldText, value); }

    public void Update(int total, int good, int ng)
    {
        Total = total;
        Good = good;
        Ng = ng;
        var percentage = total == 0 ? 0 : (double)good / total * 100;
        YieldText = percentage.ToString("F2") + "%";
    }

    public void Add(bool isNg)
    {
        Total++;
        if (isNg)
            Ng++;
        else
            Good++;
        var percentage = Total == 0 ? 0 : (double)Good / Total * 100;
        YieldText = percentage.ToString("F2") + "%";
    }

    private void SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (Equals(field, value))
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

internal sealed record RecentStatisticsRow(
    string TimeText,
    string Station,
    string Barcode,
    string Result,
    bool IsNg,
    DateTimeOffset OccurredAt = default);
