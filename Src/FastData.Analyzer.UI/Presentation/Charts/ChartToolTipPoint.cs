using LiveChartsCore.Defaults;

namespace Genbox.FastData.Analyzer.UI.Presentation.Charts;

/// <summary>A chart point carrying its own tooltip heading and rows.</summary>
internal sealed class ChartToolTipPoint(double x, double y, string title, IReadOnlyList<ChartToolTipRow> rows) : ObservablePoint(x, y)
{
    public string ToolTipTitle => title;
    public IReadOnlyList<ChartToolTipRow> ToolTipRows => rows;
}