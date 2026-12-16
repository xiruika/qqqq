using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace Plugins.BatteryStatistics;

internal static class CellArchiveReader
{
    public static (string Station, bool IsNg) Read(string path)
    {
        using var parser = new TextFieldParser(path, Encoding.UTF8, detectEncoding: true)
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false
        };
        parser.SetDelimiters(",");

        var header = ReadNonEmptyFields(parser);
        if (header is null)
            throw new InvalidDataException("CSV 文件缺少表头。");

        var stationIndex = Array.IndexOf(header, "叠片工位");
        var layerIndex = Array.IndexOf(header, "叠片层数");
        var resultIndex = Array.IndexOf(header, "单层对齐度结果");
        if (stationIndex < 0 || layerIndex < 0 || resultIndex < 0)
            throw new InvalidDataException("CSV 表头缺少必要字段。");

        var retained = new List<(int Layer, string Station, string Result)>();
        while (ReadNonEmptyFields(parser) is { } fields)
        {
            var requiredIndex = Math.Max(stationIndex, Math.Max(layerIndex, resultIndex));
            if (fields.Length <= requiredIndex)
                throw new InvalidDataException("CSV 数据行缺少必要字段。");

            if (!int.TryParse(fields[layerIndex].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var layer))
                continue;

            if (retained.Count > 0)
            {
                var previousLayer = retained[^1].Layer;
                if (layer < previousLayer)
                    continue;

                if (layer == previousLayer)
                {
                    retained[^1] = (layer, fields[stationIndex].Trim(), fields[resultIndex].Trim());
                    continue;
                }
            }

            retained.Add((layer, fields[stationIndex].Trim(), fields[resultIndex].Trim()));
        }

        if (retained.Count == 0)
            throw new InvalidDataException("CSV 中没有有效层号。");

        string? station = null;
        var isNg = false;
        foreach (var record in retained)
        {
            var currentStation = record.Station;
            if (currentStation is not ("C" or "D" or "E"))
                throw new InvalidDataException("叠片工位必须为 C、D 或 E。");

            if (station is null)
                station = currentStation;
            else if (!string.Equals(station, currentStation, StringComparison.Ordinal))
                throw new InvalidDataException("CSV 中包含混合叠片工位。");

            if (record.Result.Equals("NG", StringComparison.OrdinalIgnoreCase))
                isNg = true;
            else if (!record.Result.Equals("OK", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("单层对齐度结果必须为 OK 或 NG。");
        }

        return (station!, isNg);
    }

    private static string[]? ReadNonEmptyFields(TextFieldParser parser)
    {
        while (!parser.EndOfData)
        {
            var fields = parser.ReadFields();
            if (fields is not null && (fields.Length != 1 || !string.IsNullOrWhiteSpace(fields[0])))
                return fields;
        }

        return null;
    }
}
