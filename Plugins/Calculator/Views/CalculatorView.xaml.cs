using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Plugins.Calculator.Views
{
    /// <summary>
    /// 计算器界面。
    /// 这里只保留 InitializeComponent，按钮和计算逻辑都在 CalculatorViewModel 中。
    /// </summary>
    public partial class CalculatorView : UserControl
    {
        public CalculatorView()
        {
            InitializeComponent();
        }
    }
}
