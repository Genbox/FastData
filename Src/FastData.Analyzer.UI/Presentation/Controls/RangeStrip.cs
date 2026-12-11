using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Genbox.FastData.Analyzer.UI.Presentation.Controls;

/// <summary>A thin track with a filled and an optional hollow marker at relative positions.</summary>
internal sealed class RangeStrip : Control
{
    private const double MarkerRadius = 5.0d;
    public static readonly StyledProperty<double?> PrimaryPositionProperty = AvaloniaProperty.Register<RangeStrip, double?>(nameof(PrimaryPosition));
    public static readonly StyledProperty<double?> SecondaryPositionProperty = AvaloniaProperty.Register<RangeStrip, double?>(nameof(SecondaryPosition));
    public static readonly StyledProperty<IBrush?> TrackBrushProperty = AvaloniaProperty.Register<RangeStrip, IBrush?>(nameof(TrackBrush));
    public static readonly StyledProperty<IBrush?> MarkerBrushProperty = AvaloniaProperty.Register<RangeStrip, IBrush?>(nameof(MarkerBrush));
    public static readonly StyledProperty<IBrush?> BackgroundProperty = AvaloniaProperty.Register<RangeStrip, IBrush?>(nameof(Background));

    static RangeStrip()
    {
        AffectsRender<RangeStrip>(PrimaryPositionProperty, SecondaryPositionProperty, TrackBrushProperty, MarkerBrushProperty, BackgroundProperty);
        HeightProperty.OverrideDefaultValue<RangeStrip>((MarkerRadius * 2.0d) + 2.0d);
    }

    public double? PrimaryPosition { get => GetValue(PrimaryPositionProperty); set => SetValue(PrimaryPositionProperty, value); }
    public double? SecondaryPosition { get => GetValue(SecondaryPositionProperty); set => SetValue(SecondaryPositionProperty, value); }
    public IBrush? TrackBrush { get => GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public IBrush? MarkerBrush { get => GetValue(MarkerBrushProperty); set => SetValue(MarkerBrushProperty, value); }

    /// <summary>Fill inside the hollow marker, normally the surface it sits on.</summary>
    public IBrush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        double left = MarkerRadius + 1.0d;
        double width = Math.Max(0.0d, Bounds.Width - (left * 2.0d));
        double middle = Bounds.Height / 2.0d;
        context.DrawRectangle(TrackBrush, null, new RoundedRect(new Rect(left, middle - 2.0d, width, 4.0d), 2.0d));

        if (SecondaryPosition is {} secondary)
            context.DrawEllipse(Background, new Pen(MarkerBrush, 2.0d), new Point(left + (width * Math.Clamp(secondary, 0.0d, 1.0d)), middle), MarkerRadius - 1.0d, MarkerRadius - 1.0d);

        if (PrimaryPosition is {} primary)
            context.DrawEllipse(MarkerBrush, null, new Point(left + (width * Math.Clamp(primary, 0.0d, 1.0d)), middle), MarkerRadius, MarkerRadius);
    }
}