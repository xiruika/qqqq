using Contracts;

namespace Plugins.Calculator;

/// <summary>
/// 计算器插件的清单元数据。
/// 编译后由 PluginManifestGenerator 序列化成 Calculator.json。
/// </summary>
public sealed class CalculatorManifest : PluginManifestBase<CalculatorPlugin>
{
    public override string Id => "com.example.calculator";
    public override string Name => "计算器";
    public override string Description => "一个简单的加减乘除计算器插件。";
    public override string Author => "xiruika";
    public override string Version => "1.0.0";
}
