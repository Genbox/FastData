using Avalonia;
using Avalonia.Controls;

namespace Genbox.FastData.Analyzer.UI.Presentation.Controls;

/// <summary>Places a title on the left and its tools on the right, or the tools on a second row when both do not fit. Used by chart and page headers.</summary>
internal sealed class ChartHeaderLayout : Panel
{
    public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<ChartHeaderLayout, double>(nameof(Spacing), 8.0d);
    private bool _wrapped;

    static ChartHeaderLayout()
    {
        AffectsMeasure<ChartHeaderLayout>(SpacingProperty);
    }

    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count != 2)
            throw new InvalidOperationException("A header holds exactly a title and its tools.");

        Control title = Children[0];
        Control tools = Children[1];
        tools.Measure(availableSize);
        title.Measure(availableSize);
        double width = title.DesiredSize.Width + Spacing + tools.DesiredSize.Width;
        _wrapped = tools.IsVisible && tools.DesiredSize.Width > 0.0d && width > availableSize.Width;

        if (!_wrapped)
            return new Size(Math.Min(width, availableSize.Width), Math.Max(title.DesiredSize.Height, tools.DesiredSize.Height));

        return new Size(Math.Max(title.DesiredSize.Width, tools.DesiredSize.Width), title.DesiredSize.Height + Spacing + tools.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Control title = Children[0];
        Control tools = Children[1];

        if (_wrapped)
        {
            title.Arrange(new Rect(0.0d, 0.0d, finalSize.Width, title.DesiredSize.Height));
            tools.Arrange(new Rect(0.0d, title.DesiredSize.Height + Spacing, Math.Min(finalSize.Width, tools.DesiredSize.Width), tools.DesiredSize.Height));
            return finalSize;
        }

        double toolsWidth = Math.Min(finalSize.Width, tools.DesiredSize.Width);
        title.Arrange(new Rect(0.0d, 0.0d, Math.Max(0.0d, finalSize.Width - toolsWidth - Spacing), finalSize.Height));
        tools.Arrange(new Rect(finalSize.Width - toolsWidth, 0.0d, toolsWidth, finalSize.Height));
        return finalSize;
    }
}