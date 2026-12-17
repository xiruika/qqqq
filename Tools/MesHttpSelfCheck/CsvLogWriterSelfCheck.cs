using System.Globalization;
using System.IO;
using System.Text;
using DataCollectionSystem.Logging;

internal static class CsvLogWriterSelfCheck
{
    public static void Run(List<string> failures)
    {
        var dir = Path.Combine(
            Path.GetTempPath(),
            "DataCollectionSystem-SelfCheck-" + Guid.NewGuid().ToString("N"));

        try
        {
            using (var first = new CsvLogWriter(dir))
            {
                first.Write("first");

                using (var second = new CsvLogWriter(dir))
                {
                    second.Write("second");
                }

                first.Write("third");
            }

            var path = Path.Combine(
                dir,
                DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv");
            var lines = File.ReadAllLines(path, Encoding.UTF8);

            if (lines.Length != 4 || !lines[0].EndsWith("时间,内容"))
            {
                failures.Add("CSV 日志表头或条目数量不正确。");
            }
            else if (!lines[1].EndsWith("\"first\"") ||
                     !lines[2].EndsWith("\"second\"") ||
                     !lines[3].EndsWith("\"third\""))
            {
                failures.Add("多个日志写入器写同一 CSV 时覆盖了已有日志。");
            }
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }
}
