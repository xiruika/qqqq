using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Contracts;
/* 读取一个 .NET 插件程序集（DLL），通过反射找到其中的插件清单（Manifest）配置，
 * 提取相关信息后生成一个 JSON 格式的清单文件。
 */

//// 1. 校验命令行参数。该程序需要两个参数：输入的插件 DLL 路径 和 输出的 JSON 路径
if (args.Length != 2)
{
    Console.Error.WriteLine(
        "用法: PluginManifestGenerator <插件程序集路径> <输出 json 路径>");
    return 2;
}

try
{
    // 2. 获取绝对路径，并提取插件所在的目录
    var assemblyPath = Path.GetFullPath(args[0]);
    var outputPath = Path.GetFullPath(args[1]);
    // 插件所在目录；因为是绝对路径，GetDirectoryName 不会返回 null，
    // 末尾的 ! 是“null 包容运算符”，只是让编译器闭嘴，不做运行时检查
    var pluginDirectory = Path.GetDirectoryName(assemblyPath)!;

    // 插件依赖的三方 dll 通常就在插件输出目录里，但这个目录不在本工具的默认探测路径中。
    // Resolving 事件在“常规解析失败后”才被触发，这里按 “目录 + 简单名.dll” 找一下。
    AssemblyLoadContext.Default.Resolving += (context, assemblyName) =>
    {
        var localPath = Path.Combine(
            pluginDirectory,
            assemblyName.Name + ".dll");

        return File.Exists(localPath)
            ? context.LoadFromAssemblyPath(localPath)
            : null;
    };

    var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(
        assemblyPath);

    var manifestType = FindManifestType(assembly);

    var manifest = Activator.CreateInstance(manifestType) as IPluginManifest
        ?? throw new InvalidOperationException(
            $"无法创建清单实例：{manifestType.FullName}");

    var entryType = manifest.EntryType;

    if (entryType.Assembly != assembly)
    {
        throw new InvalidOperationException(
            $"EntryType 必须位于插件程序集内：{entryType.FullName}");
    }

    if (!typeof(IPlugin).IsAssignableFrom(entryType))
    {
        throw new InvalidOperationException(
            $"EntryType 未实现 IPlugin：{entryType.FullName}");
    }

    var manifestData = new
    {
        id = manifest.Id,
        name = manifest.Name,
        description = manifest.Description,
        author = manifest.Author,
        version = manifest.Version,
        entryAssembly = Path.GetFileName(assemblyPath),
        entryType = entryType.FullName
    };

    var json = JsonSerializer.Serialize(
        manifestData,
        new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });

    Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

    File.WriteAllText(
        outputPath,
        json + Environment.NewLine,
        new UTF8Encoding(false));

    Console.WriteLine($"已生成插件清单：{outputPath}");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"生成插件清单失败：{ex}");
    return 1;
}

static Type FindManifestType(Assembly assembly)
{
    Type[] types;

    try
    {
        types = assembly.GetTypes();
    }
    catch (ReflectionTypeLoadException ex)
    {
        types = ex.Types
            .Where(type => type is not null)
            .Cast<Type>()
            .ToArray();
    }

    var candidates = types
        .Where(type =>
            !type.IsAbstract &&
            typeof(IPluginManifest).IsAssignableFrom(type))
        .ToArray();

    return candidates.Length switch
    {
        1 => candidates[0],

        0 => throw new InvalidOperationException(
            "程序集中没有找到 IPluginManifest 实现。"),

        _ => throw new InvalidOperationException(
            "程序集中存在多个 IPluginManifest 实现：" +
            string.Join(", ", candidates.Select(type => type.FullName)))
    };
}
