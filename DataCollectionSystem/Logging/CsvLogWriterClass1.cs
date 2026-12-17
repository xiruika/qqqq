using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DataCollectionSystem.Logging
{
    public sealed class CsvLogWriter : IDisposable
    {
        private readonly object _gate = new();
        private readonly string _directory;
        private readonly Mutex _mutex;
        private FileStream? _stream;
        private StreamWriter? _writer;
        private DateOnly _currentDate;

        public CsvLogWriter(string directory)
        {
            _directory = directory;

            var key = Convert.ToHexString(SHA256.HashData(
                Encoding.UTF8.GetBytes(Path.GetFullPath(directory))));

            // 多个宿主实例可能同时写同一个 CSV，必须串行写，否则旧实例会从过期的文件位置覆盖新内容。
            _mutex = new Mutex(false, $"Local\\DataCollectionSystem.CsvLog.{key}");
        }

        public void Write(string message)
        {
            var now = DateTime.Now;

            lock (_gate)
            {
                var locked = false;

                try
                {
                    try
                    {
                        locked = _mutex.WaitOne(TimeSpan.FromSeconds(5));
                    }
                    catch (AbandonedMutexException)
                    {
                        locked = true;
                    }

                    if (!locked)
                    {
                        return;
                    }

                    var date = DateOnly.FromDateTime(now);

                    if (_writer is null || date != _currentDate)
                    {
                        Open(date);
                    }

                    // FileMode.Append 只在打开时定位一次末尾，其他实例追加后本实例的位置已经过期。
                    _stream!.Seek(0, SeekOrigin.End);
                    _writer!.WriteLine(string.Join(
                        ",",
                        Csv(now.ToString(
                            "yyyy-MM-dd HH:mm:ss.fff",
                            CultureInfo.InvariantCulture)),
                        Csv(message)));
                }
                catch (Exception ex)
                {
                    // 写日志失败不能影响宿主和插件。
                    // 关闭句柄，下一条日志会重新尝试创建文件。
                    System.Diagnostics.Debug.WriteLine(
                        $"写 CSV 日志失败：{ex}");
                    CloseWriter();
                }
                finally
                {
                    if (locked)
                    {
                        _mutex.ReleaseMutex();
                    }
                }
            }
        }

        private void Open(DateOnly date)
        {
            CloseWriter();
            Directory.CreateDirectory(_directory);

            var path = Path.Combine(
                _directory,
                date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv");

            var stream = new FileStream(
                path,
                FileMode.Append,
                FileAccess.Write,
                FileShare.ReadWrite);

            var isNew = stream.Length == 0;
            _stream = stream;

            _writer = new StreamWriter(
                stream,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: true))
            {
                AutoFlush = true
            };

            _currentDate = date;

            if (isNew)
            {
                _writer.WriteLine("时间,内容");
            }
        }

        private static string Csv(string? value)
        {
            value ??= string.Empty;

            // 让一条日志只占 CSV 的一行；
            // 异常堆栈中的换行转成可见的 \n 文本。
            value = value
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Replace("\n", "\\n");

            // 所有字段都加引号，内部的 " 变成 ""。
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private void CloseWriter()
        {
            _writer?.Dispose();
            _writer = null;
            _stream = null;
        }

        public void Dispose()
        {
            lock (_gate)
            {
                CloseWriter();
                _mutex.Dispose();
            }
        }
    }
}
