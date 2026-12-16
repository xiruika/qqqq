using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Globalization;

namespace Plugins.Calculator.ViewModels;

/// <summary>
/// 计算器界面的 ViewModel。
/// 它只处理数据和命令，不直接操作 WPF 控件，方便单独测试。
/// </summary>
public partial class CalculatorViewModel : ObservableObject
{
    /// <summary>左操作数，绑定到第一个输入框。</summary>
    [ObservableProperty]
    private string _leftOperand = "0";

    /// <summary>右操作数，绑定到第二个输入框。</summary>
    [ObservableProperty]
    private string _rightOperand = "0";

    /// <summary>计算结果，绑定到结果文字。</summary>
    [ObservableProperty]
    private string _result = "0";

    /// <summary>输入错误或除零错误提示。</summary>
    [ObservableProperty]
    private string? _error;

    /// <summary>加法命令，绑定到“+”按钮。</summary>
    [RelayCommand]
    private void Add()
    {
        Calculate((left, right) => left + right);
    }

    /// <summary>减法命令，绑定到“-”按钮。</summary>
    [RelayCommand]
    private void Subtract()
    {
        Calculate((left, right) => left - right);
    }

    /// <summary>乘法命令，绑定到“×”按钮。</summary>
    [RelayCommand]
    private void Multiply()
    {
        Calculate((left, right) => left * right);
    }

    /// <summary>除法命令，绑定到“÷”按钮。</summary>
    [RelayCommand]
    private void Divide()
    {
        Calculate((left, right) =>
        {
            if (right == 0)
            {
                throw new DivideByZeroException();
            }

            return left / right;
        });
    }

    /// <summary>
    /// 四个运算按钮共用的计算逻辑：
    /// 先检查输入，再执行运算，最后更新 Result 或 Error。
    /// </summary>
    private void Calculate(Func<double, double, double> operation)
    {
        Error = null;

        if (!TryParse(LeftOperand, out var left) ||
            !TryParse(RightOperand, out var right))
        {
            Error = "请输入有效数字。";
            Result = string.Empty;
            return;
        }

        try
        {
            var value = operation(left, right);
            Result = value.ToString("G", CultureInfo.InvariantCulture);
        }
        catch (DivideByZeroException)
        {
            Error = "除数不能为 0。";
            Result = string.Empty;
        }
    }

    /// <summary>按“不依赖系统区域设置”的格式解析数字。</summary>
    private static bool TryParse(string text, out double value)
    {
        return double.TryParse(
            text,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out value);
    }
}
