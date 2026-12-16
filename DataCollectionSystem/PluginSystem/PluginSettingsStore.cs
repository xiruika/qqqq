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

    public PluginSettingsStore()
    {
        _filePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DataCollectionSystem",
            "plugins.json");
    }

    /// <summary>
    /// 返回已启用插件 ID。
    /// null 表示配置文件不存在（第一次运行），由管理器决定默认值。
    /// 空集合表示用户已经禁用了全部插件。
    /// </summary>
    public HashSet<string>? Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return null;
            }

            var json = File.ReadAllText(_filePath);
            var settings = JsonSerializer.Deserialize<Settings>(json, JsonOptions);

            return new HashSet<string>(
                settings?.Enabled ?? new List<string>(),
                StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            // 配置损坏时按“全部禁用”处理，避免意外启用插件。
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

            File.WriteAllText(
                _filePath,
                JsonSerializer.Serialize(settings, JsonOptions));
        }
        catch
        {
            // 设置保存失败不应影响插件运行。
        }
    }
}