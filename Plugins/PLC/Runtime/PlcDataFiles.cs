using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;

namespace Plugins.PLC;

public sealed record PendingCellExit(CellExit Event, string? ArchivePath);

internal sealed class PlcDataFiles(string dataDirectory)
{
    private static readonly Encoding CsvEncoding = new UTF8Encoding(true);
    private readonly object _gate = new();
    private readonly HashSet<Guid> _inFlight = [];

    public void SaveProduction(ProductionData data)
    {
        var date = data.At.ToLocalTime();
        var directory = Path.Combine(dataDirectory, "production", $"{date:yyyy-MM-dd}");
        var values = data.Values;
        try
        {
            var (header, fields) = PlcCsvMapping.Map(data);
            directory = data.Kind switch
            {
                PlcDataKind.Coil => Path.Combine(directory, "模切数据"),
                PlcDataKind.Battery => Path.Combine(dataDirectory, "production", "temp"),
                _ => directory
            };

            var name = data.Kind switch
            {
                PlcDataKind.Coil => $"{SafeName(values[0])}_{(values[31] == "1" ? "B" : "A")}_{date:yyyyMMdd}_{SafeName(values[5])}",
                PlcDataKind.Battery => CellFilename(values[4]),
                _ => $"{SafeName(values[0])}_{date:yyyyMMdd}_踢废数据"
            };
            Append(Path.Combine(directory, name + ".csv"), header, fields);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidDataException)
        {
            Append(Path.Combine(dataDirectory, "production", "unmapped", $"{date:yyyy-MM-dd}_{data.Kind}_{values.Count}.csv"),
                Enumerable.Range(0, values.Count).Select(index => $"PLC[{index}]"), values);
            throw;
        }
    }

    public PendingCellExit PrepareExit(CellExit item, string machineNo)
    {
        lock (_gate)
        {
            var pending = Find(item.RequestId);
            var date = item.At.ToLocalTime();
            var source = Path.Combine(dataDirectory, "production", "temp", CellFilename(item.InternalCode) + ".csv");
            var archive = pending?.ArchivePath ?? Path.Combine(dataDirectory, "production", $"{date:yyyy-MM-dd}", "电芯数据",
                $"{SafeName(machineNo)}_{date:yyyyMMdd_HH-mm-ss}_{SafeName(item.Barcode)}_{item.RequestId:N}.csv");
            var job = pending ?? new PendingCellExit(item, File.Exists(source) || File.Exists(archive) ? archive : null);
            // Keep the request on disk if archiving or the downstream response is interrupted.
            SaveJson(JobFile(item.RequestId), job);
            if (job.ArchivePath != null)
            {
                if (!File.Exists(archive))
                    ReplaceBarcode(source, archive, item.Barcode);
                File.Delete(source);
            }
            return job;
        }
    }

    public IReadOnlyList<PendingCellExit> Pending()
    {
        lock (_gate)
        {
            var folder = Path.GetDirectoryName(JobFile(Guid.Empty))!;
            if (!Directory.Exists(folder))
                return [];
            return Directory.EnumerateFiles(folder, "*.json").Select(ReadJson)
                .OfType<PendingCellExit>().OrderBy(job => job.Event.At).ToArray();
        }
    }

    public PendingCellExit? Find(Guid id)
    {
        lock (_gate)
        {
            var filename = JobFile(id);
            return File.Exists(filename) ? ReadJson(filename) : null;
        }
    }

    public bool ReserveResult(Guid id)
    {
        lock (_gate)
            return File.Exists(JobFile(id)) && _inFlight.Add(id);
    }

    public void CompleteResult(PendingCellExit job, bool written, bool saveOffline)
    {
        lock (_gate)
        {
            var id = job.Event.RequestId;
            try
            {
                if (!written)
                    return;
                if (saveOffline)
                    SaveJson(Path.Combine(dataDirectory, "cell-exit", "offline", id.ToString("N") + ".json"), job);
                File.Delete(JobFile(id));
            }
            finally
            {
                _inFlight.Remove(id);
            }
        }
    }

    private string JobFile(Guid id) => Path.Combine(dataDirectory, "cell-exit", "pending", id.ToString("N") + ".json");

    private static PendingCellExit? ReadJson(string filename)
    {
        using var stream = File.OpenRead(filename);
        return JsonSerializer.Deserialize<PendingCellExit>(stream);
    }

    private static void SaveJson(string filename, PendingCellExit job)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filename)!);
        var temporary = filename + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(job));
            File.Move(temporary, filename, true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static void Append(string filename, IEnumerable<string> headers, IEnumerable<string> values)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filename)!);
        var newFile = !File.Exists(filename);
        using var writer = new StreamWriter(filename, append: true, CsvEncoding);
        if (newFile)
            writer.WriteLine(ToCsv(headers));
        writer.WriteLine(ToCsv(values));
    }

    private static void ReplaceBarcode(string source, string target, string barcode)
    {
        using var csv = new TextFieldParser(source, CsvEncoding)
        {
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false
        };
        csv.SetDelimiters(",");
        var header = csv.ReadFields() ?? throw new InvalidDataException("电芯暂存数据缺少表头。");
        var barcodeColumn = Array.IndexOf(header, "裸电芯条码");
        if (barcodeColumn < 0)
            throw new InvalidDataException("电芯暂存数据缺少条码列。");

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temporary = target + ".tmp";
        try
        {
            using (var writer = new StreamWriter(temporary, append: false, CsvEncoding))
            {
                writer.WriteLine(ToCsv(header));
                while (!csv.EndOfData)
                {
                    var line = csv.ReadFields()!;
                    if (line.Length != header.Length)
                        throw new InvalidDataException("电芯暂存数据行与表头列数不符。");
                    line[barcodeColumn] = barcode;
                    writer.WriteLine(ToCsv(line));
                }
            }
            File.Move(temporary, target);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static string ToCsv(IEnumerable<string> fields) => string.Join(',', fields.Select(field =>
        field == null ? "" : field.IndexOfAny([',', '"', '\r', '\n']) < 0 ? field : "\"" + field.Replace("\"", "\"\"") + "\""));

    private static string SafeName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(value.Take(60).Select(character => invalid.Contains(character) ? '_' : character).ToArray()).TrimEnd('.', ' ');
        return clean.Length == 0 ? "_" : clean;
    }

    private static string CellFilename(string internalCode) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(internalCode.ToUpperInvariant())));
}
