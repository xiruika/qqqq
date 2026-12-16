using System.Windows;
using System.Windows.Controls;

namespace Plugins.BatteryStatistics.Views;

public partial class BatteryStatisticsView : UserControl
{
    public BatteryStatisticsView()
    {
        InitializeComponent();
        SizeChanged += OnViewSizeChanged;
        UpdateMetricColumns(ActualWidth);
    }

    private void OnViewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateMetricColumns(e.NewSize.Width);
    }

    private void UpdateMetricColumns(double width)
    {
        MetricGrid.Columns = width < 720 ? 2 : 4;
    }
}
