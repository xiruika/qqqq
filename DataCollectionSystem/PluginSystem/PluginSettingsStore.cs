using System.IO;
using System.Text.Json;

namespace DataCollectionSystem.PluginSystem;

/// <summary>
/// 负责保存“哪些插件被用户启用”的配置。
/// 配置文件位置：
/// %LocalAppData%\DataCollectionSystem\plugins.json
/// </summary>
internal sealed class PluginSettingsStore
{
    /// <summary>配置文件的 JSON 结构，只有一个 Enabled 列表。</summary>
    private sealed class Settings
    {
        public Settings()
        {
        }

        /// <summary>已启用插件的 ID 列表。</summary>
        public List<string> Enabled { get; set; } = new();
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly string _filePath;
    private readonly Action<string>? _log;

    public PluginSettingsStore(Action<string>? log = null)
    {
        _filePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DataCollectionSystem",
            "plugins.json");
        _log = log;
    }

    /// <summary>
    /// 返回已启用插件 ID。
    /// null 表示配置文件不存在（第一次运行），由管理器决定默认值。
    /// 空集合表示用户已经禁用了全部插件。
    /// </summary>
    public HashSet<string>? Load()
    {
        if (!File.Exists(_filePath))
        {
            return null;
        }

        try
        {
            return Read(_filePath);
        }
        catch (Exception exception)
        {
            var backup = _filePath + ".bak";
            if (File.Exists(backup))
            {
                try
                {
                    var restored = Read(backup);
                    _log?.Invoke($"插件启用配置损坏，已从备份恢复：{exception.Message}");
                    return restored;
                }
                catch (Exception backupException)
                {
                    _log?.Invoke($"插件启用配置及其备份均无法读取：{backupException.Message}");
                    return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                }
            }

            // 配置损坏且没有可用备份时按“全部禁用”处理，避免意外启用插件。
            _log?.Invoke($"插件启用配置损坏，已按全部禁用处理：{exception.Message}");
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// 保存已启用插件 ID。
    /// 保存失败只影响“下次启动是否记得”，不应该让当前程序崩溃。
    /// </summary>
    public void Save(IEnumerable<string> enabledPluginIds)
    {
        try
        {
            var directory = Path.GetDirectoryName(_filePath);

            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var settings = new Settings
            {
                Enabled = enabledPluginIds
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                    .ToList()
            };

            var temporaryFile = _filePath + ".tmp";
            try
            {
                File.WriteAllText(
                    temporaryFile,
                    JsonSerializer.Serialize(settings, JsonOptions));
                if (File.Exists(_filePath))
                    File.Replace(temporaryFile, _filePath, _filePath + ".bak");
                else
                    File.Move(temporaryFile, _filePath);
            }
            finally
            {
                File.Delete(temporaryFile);
            }
        }
        catch
        {
            // 设置保存失败不应影响插件运行。
        }
    }

    private static HashSet<string> Read(string path)
    {
        var json = File.ReadAllText(path);
        var settings = JsonSerializer.Deserialize<Settings>(json, JsonOptions);
        return new HashSet<string>(
            settings?.Enabled ?? new List<string>(),
            StringComparer.OrdinalIgnoreCase);
    }
}