using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace Genbox.FastData.Analyzer.UI.Presentation.Controls;

/// <summary>A line icon scaled to fit its size and stroked with the inherited <see cref="Foreground" />.</summary>
/// <remarks>
/// By default the geometry's own bounds are stretched to fit. Setting <see cref="DesignSize" /> instead scales the grid the icon was drawn on,
/// which keeps sparse icons (such as a pair of chevrons) at their designed proportions and position.
/// </remarks>
/// <remarks>
/// The icon defaults are property defaults and a style-priority binding rather than a class style, so values set locally or inside a control template
/// (such as <see cref="Avalonia.Controls.Shapes.Shape.Stroke" /> or a size) always win. A class style would apply as a style trigger, which outranks template values.
/// </remarks>
internal sealed class StrokeIcon : Path
{
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TemplatedControl.ForegroundProperty.AddOwner<StrokeIcon>();
    public static readonly StyledProperty<double> DesignSizeProperty = AvaloniaProperty.Register<StrokeIcon, double>(nameof(DesignSize), double.NaN);

    static StrokeIcon()
    {
        WidthProperty.OverrideDefaultValue<StrokeIcon>(18.0d);
        HeightProperty.OverrideDefaultValue<StrokeIcon>(18.0d);
        StretchProperty.OverrideDefaultValue<StrokeIcon>(Stretch.Uniform);
        StrokeThicknessProperty.OverrideDefaultValue<StrokeIcon>(2.0d);
        StrokeLineCapProperty.OverrideDefaultValue<StrokeIcon>(PenLineCap.Round);
        StrokeJoinProperty.OverrideDefaultValue<StrokeIcon>(PenLineJoin.Round);
        VerticalAlignmentProperty.OverrideDefaultValue<StrokeIcon>(VerticalAlignment.Center);
        AffectsGeometry<StrokeIcon>(DesignSizeProperty, WidthProperty, HeightProperty);
    }

    [SuppressMessage("Correctness", "IDISP004:Don't ignore created IDisposable", Justification = "The binding is to the icon itself and lives exactly as long as it.")]
    public StrokeIcon()
    {
        Bind(StrokeProperty, this.GetObservable(ForegroundProperty), BindingPriority.Style);
    }

    /// <summary>The stroke used unless <see cref="Avalonia.Controls.Shapes.Shape.Stroke" /> is set. Inherited from the enclosing control.</summary>
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>The side of the square grid <see cref="Avalonia.Controls.Shapes.Path.Data" /> was drawn on, or NaN to stretch the geometry's bounds. Setting it replaces <see cref="Avalonia.Controls.Shapes.Shape.Stretch" />.</summary>
    public double DesignSize
    {
        get => GetValue(DesignSizeProperty);
        set => SetValue(DesignSizeProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // The grid scaling happens in the geometry, so the shape must not stretch it again.
        if (change.Property == DesignSizeProperty)
            SetCurrentValue(StretchProperty, double.IsNaN(DesignSize) ? Stretch.Uniform : Stretch.None);
    }

    protected override Geometry? CreateDefiningGeometry()
    {
        double size = Math.Min(Width, Height);

        if (Data is not {} data || double.IsNaN(DesignSize) || !double.IsFinite(size))
            return Data;

        double scale = size / DesignSize;
        Geometry scaled = data.Clone();
        scaled.Transform = new ScaleTransform(scale, scale);
        return scaled;
    }
}