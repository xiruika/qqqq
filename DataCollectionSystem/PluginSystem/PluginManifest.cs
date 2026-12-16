using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DataCollectionSystem.PluginSystem;
/// <summary>
/// 插件清单（例如 Calculator.json）对应的数据模型。
/// 清单告诉宿主：插件叫什么、作者是谁、入口 dll 和入口类是什么。
/// </summary>
internal sealed class PluginManifest
{
    // 插件 ID 只能包含字母、数字、点、下划线和短横线。
    private static readonly Regex IdPattern =
        new("^[A-Za-z0-9._-]+$", RegexOptions.Compiled);

    // 读取 JSON 时的宽松设置，方便初学者调试：
    // 忽略属性名大小写、允许注释、允许末尾多余逗号。
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public PluginManifest()
    {
    }

    /// <summary>插件唯一标识，建议使用反向域名，例如 com.example.calculator。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>插件显示名称。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>插件说明，显示在插件列表中。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>插件作者。</summary>
    public string Author { get; init; } = string.Empty;

    /// <summary>插件版本，例如 1.0.0。</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>入口程序集文件名，例如 Calculator.dll。为空时默认使用清单同名 dll。</summary>
    public string? EntryAssembly { get; init; }

    /// <summary>入口类的完整类型名，例如 Plugins.Calculator.CalculatorPlugin。</summary>
    public string? EntryType { get; init; }


    /// <summary>
    /// 从磁盘读取并解析插件清单。
    /// 如果 JSON 格式错误或缺少必填字段，会抛出异常，由 PluginManager 捕获并记录日志。
    /// </summary>
    public static PluginManifest Load(string path)
    {
        var json = File.ReadAllText(path);

        var manifest = JsonSerializer.Deserialize<PluginManifest>(
            json,
            JsonOptions) ?? throw new InvalidDataException("插件清单内容为空。");

        manifest.Validate();
        return manifest;
    }

    /// <summary>检查清单中的必填字段是否合法。</summary>
    private void Validate()
    {
        if (string.IsNullOrWhiteSpace(Id) || !IdPattern.IsMatch(Id))
        {
            throw new InvalidDataException(
                "插件清单的 id 不能为空，且只能包含字母、数字、点、下划线和短横线。");
        }

        if (string.IsNullOrWhiteSpace(Name))
        {
            throw new InvalidDataException("插件清单的 name 不能为空。");
        }

        if (string.IsNullOrWhiteSpace(Version) ||
            !System.Version.TryParse(Version, out _))
        {
            throw new InvalidDataException(
                "插件清单的 version 必须是有效版本号，例如 1.0.0。");
        }

        if (!string.IsNullOrWhiteSpace(EntryAssembly) &&
            Path.IsPathRooted(EntryAssembly))
        {
            throw new InvalidDataException("entryAssembly 必须是相对路径。");
        }
    }
}