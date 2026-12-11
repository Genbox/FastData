namespace Genbox.FastData.Analyzer.UI.Presentation.Charts;

/// <summary>The readable values of a plotted point, with its index in its series for selection.</summary>
/// <remarks>The text is built when a list row reads it, so charts with thousands of points only format the rows that are shown.</remarks>
internal sealed class ChartDataItem(string? seriesName, ChartToolTipPoint point, int pointIndex)
{
    public string Title => string.IsNullOrEmpty(seriesName) ? point.ToolTipTitle : $"{seriesName}: {point.ToolTipTitle}";
    public string Details => string.Join("; ", point.ToolTipRows.Select(static row => $"{row.Label}: {row.Value}"));
    public string AccessibleName => $"{Title}. {Details}";
    public int PointIndex => pointIndex;
}