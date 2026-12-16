using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Plugins.BatteryStatistics;

internal sealed record StatisticsRecord(
    Guid RequestId,
    DateTimeOffset OccurredAt,
    string Station,
    string Barcode,
    bool IsNg);

internal sealed class StatisticsStore
{
    private const int MaxCachedDates = 3;
    private static readonly UTF8Encoding Utf8WithoutBom = new(false);
    private readonly string _directory;
    private readonly Action<string, Exception?> _diagnostic;
    private readonly object _gate = new();
    private readonly Dictionary<DateTime, DateBucket> _loadedDates = new();
    private readonly Dictionary<(DateTime Date, int Shift), StatisticsRecord[]> _queryCache = new();

    public StatisticsStore(string dataDirectory, Action<string, Exception?> diagnostic)
    {
        _directory = dataDirectory;
        _diagnostic = diagnostic;
        Directory.CreateDirectory(_directory);
    }

    public bool Append(StatisticsRecord record)
    {
        lock (_gate)
        {
            if (record.RequestId == Guid.Empty)
                throw new InvalidDataException("请求编号无效。");
            if (record.Station is not ("C" or "D" or "E"))
                throw new InvalidDataException("叠片工位必须为 C、D 或 E。");

            var productionDate = GetProductionDate(record.OccurredAt);
            var bucket = GetBucket(productionDate);
            if (!bucket.RequestIds.Add(record.RequestId))
                return false;

            var path = Path.Combine(
                _directory,
                productionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".jsonl");
            var json = JsonSerializer.Serialize(record);
            var bytes = Utf8WithoutBom.GetBytes(json + "\n");

            try
            {
                using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
                if (stream.Length > 0)
                {
                    stream.Position = stream.Length - 1;
                    if (stream.ReadByte() != (byte)'\n')
                    {
                        stream.Position = stream.Length;
                        stream.WriteByte((byte)'\n');
                    }
                }

                stream.Position = stream.Length;
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            catch
            {
                bucket.RequestIds.Remove(record.RequestId);
                throw;
            }

            bucket.Records.Add(record);
            RemoveCachedQueries(productionDate);
            return true;
        }
    }

    public IReadOnlyList<StatisticsRecord> Query(DateTime productionDate, int shiftIndex)
    {
        lock (_gate)
        {
            var date = productionDate.Date;
            var shift = shiftIndex is >= 1 and <= 2 ? shiftIndex : 0;
            var key = (date, shift);
            if (_queryCache.TryGetValue(key, out var cached))
                return cached;

            var bucket = GetBucket(date);
            var records = bucket.Records
                .Where(record => GetProductionDate(record.OccurredAt) == date &&
                    MatchesShift(record.OccurredAt, shift))
                .OrderByDescending(record => record.OccurredAt)
                .ToArray();
            _queryCache[key] = records;
            return records;
        }
    }

    public static DateTime GetProductionDate(DateTimeOffset occurredAt)
    {
        var local = occurredAt.ToLocalTime();
        return local.TimeOfDay < new TimeSpan(7, 30, 0)
            ? local.Date.AddDays(-1)
            : local.Date;
    }

    public static bool MatchesShift(DateTimeOffset occurredAt, int shiftIndex)
    {
        var local = occurredAt.ToLocalTime();
        return shiftIndex switch
        {
            1 => IsDayShift(local),
            2 => !IsDayShift(local),
            _ => true
        };
    }

    private static bool IsDayShift(DateTimeOffset localTime)
    {
        var time = localTime.TimeOfDay;
        return time >= new TimeSpan(7, 30, 0) && time <= new TimeSpan(19, 30, 0);
    }

    private DateBucket GetBucket(DateTime date)
    {
        if (_loadedDates.TryGetValue(date, out var existing))
            return existing;

        var bucket = new DateBucket();
        var path = Path.Combine(
            _directory,
            date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".jsonl");
        if (File.Exists(path))
            LoadFile(path, bucket);

        if (_loadedDates.Count >= MaxCachedDates)
        {
            var evict = _loadedDates.Keys.Where(item => item != date).OrderBy(item => item).FirstOrDefault();
            if (evict != default)
            {
                _loadedDates.Remove(evict);
                RemoveCachedQueries(evict);
            }
        }

        _loadedDates[date] = bucket;
        return bucket;
    }

    private void RemoveCachedQueries(DateTime date)
    {
        foreach (var key in _queryCache.Keys.Where(key => key.Date == date).ToArray())
            _queryCache.Remove(key);
    }

    private void LoadFile(string path, DateBucket bucket)
    {
        try
        {
            using var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var lineNumber = 0;
            while (reader.ReadLine() is { } line)
            {
                lineNumber++;
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                try
                {
                    var record = JsonSerializer.Deserialize<StatisticsRecord>(line);
                    if (record is null || record.RequestId == Guid.Empty ||
                        record.Station is not ("C" or "D" or "E") ||
                        record.Barcode is null)
                    {
                        throw new InvalidDataException("日志记录字段无效。");
                    }

                    if (bucket.RequestIds.Add(record.RequestId))
                        bucket.Records.Add(record);
                }
                catch (Exception exception) when (
                    exception is JsonException or InvalidDataException or NotSupportedException)
                {
                    _diagnostic(
                        $"忽略损坏的统计日志行：{Path.GetFileName(path)}:{lineNumber}",
                        exception);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _diagnostic($"读取统计日志失败：{path}", exception);
        }
    }

    private sealed class DateBucket
    {
        public List<StatisticsRecord> Records { get; } = [];
        public HashSet<Guid> RequestIds { get; } = [];
    }
}
