using Avalonia;
using Avalonia.Controls;

namespace Genbox.FastData.Analyzer.UI.Presentation.Controls;

/// <summary>Reflows short statistic/card collections without horizontal scrolling.</summary>
internal sealed class ResponsiveGrid : Panel
{
    public static readonly StyledProperty<double> MinimumItemWidthProperty = AvaloniaProperty.Register<ResponsiveGrid, double>(nameof(MinimumItemWidth), 160.0d);
    public static readonly StyledProperty<int> MaximumColumnsProperty = AvaloniaProperty.Register<ResponsiveGrid, int>(nameof(MaximumColumns), 4);
    private int _columns = 1;
    private double[] _rowHeights = [];

    static ResponsiveGrid()
    {
        AffectsMeasure<ResponsiveGrid>(MinimumItemWidthProperty, MaximumColumnsProperty);
    }

    public double MinimumItemWidth { get => GetValue(MinimumItemWidthProperty); set => SetValue(MinimumItemWidthProperty, value); }
    public int MaximumColumns { get => GetValue(MaximumColumnsProperty); set => SetValue(MaximumColumnsProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : MinimumItemWidth * MaximumColumns;
        _columns = Math.Clamp((int)(width / Math.Max(1.0d, MinimumItemWidth)), 1, Math.Max(1, Math.Min(MaximumColumns, Children.Count)));
        _rowHeights = new double[((Children.Count + _columns) - 1) / _columns];

        for (int i = 0; i < Children.Count; i++)
        {
            Children[i].Measure(new Size(width / _columns, double.PositiveInfinity));
            _rowHeights[i / _columns] = Math.Max(_rowHeights[i / _columns], Children[i].DesiredSize.Height);
        }

        return new Size(width, _rowHeights.Sum());
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double top = 0;
        double width = finalSize.Width / _columns;

        for (int i = 0; i < Children.Count; i++)
        {
            int row = i / _columns;
            if (i > 0 && i % _columns == 0)
                top += _rowHeights[row - 1];

            Children[i].Arrange(new Rect((i % _columns) * width, top, width, _rowHeights[row]));
        }

        return finalSize;
    }
}