using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.Composition.Animations;
using Avalonia.VisualTree;

namespace Genbox.FastData.Analyzer.UI.Presentation.Controls;

/// <summary>A ring of fading dots that the compositor rotates on the render thread, so spinning costs no UI-thread work.</summary>
internal sealed class BusySpinner : Control
{
    private const int DotCount = 8;
    private const string RotationProperty = nameof(CompositionVisual.RotationAngle);
    private static readonly TimeSpan RevolutionDuration = TimeSpan.FromMilliseconds(80 * DotCount);

    public static readonly StyledProperty<IBrush?> IndicatorBrushProperty = AvaloniaProperty.Register<BusySpinner, IBrush?>(nameof(IndicatorBrush));
    private CompositionVisual? _spinning;
    private Visual[] _visibilityAncestors = [];

    static BusySpinner()
    {
        AffectsRender<BusySpinner>(IndicatorBrushProperty);
    }

    public IBrush? IndicatorBrush
    {
        get => GetValue(IndicatorBrushProperty);
        set => SetValue(IndicatorBrushProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        base.Render(context);

        IBrush? indicatorBrush = IndicatorBrush;
        if (indicatorBrush is null)
            return;

        double size = Math.Min(Bounds.Width, Bounds.Height);
        double orbitRadius = size * 0.34d;
        double dotRadius = size * 0.09d;
        Point center = new Point(Bounds.Width / 2.0d, Bounds.Height / 2.0d);

        // The last dot leads at full opacity and the trail fades behind it in the direction of rotation.
        for (int i = 0; i < DotCount; i++)
        {
            byte alpha = byte.CreateChecked(48 + ((i + 1) * 24));
            double angle = (i * Math.Tau) / DotCount;
            Point dotCenter = new Point(center.X + (Math.Cos(angle) * orbitRadius), center.Y + (Math.Sin(angle) * orbitRadius));
            using (context.PushOpacity(alpha / 255.0d))
                context.DrawEllipse(indicatorBrush, null, dotCenter, dotRadius, dotRadius);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _visibilityAncestors = this.GetVisualAncestors().ToArray();
        foreach (Visual ancestor in _visibilityAncestors)
            ancestor.PropertyChanged += OnAncestorPropertyChanged;

        UpdateAnimation();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        foreach (Visual ancestor in _visibilityAncestors)
            ancestor.PropertyChanged -= OnAncestorPropertyChanged;

        _visibilityAncestors = [];
        StopAnimation();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty)
            UpdateAnimation();
    }

    private void OnAncestorPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == IsVisibleProperty)
            UpdateAnimation();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);

        if (_spinning != null)
            _spinning.CenterPoint = new Vector3D(e.NewSize.Width / 2.0d, e.NewSize.Height / 2.0d, 0.0d);
        else
            UpdateAnimation();
    }

    private void UpdateAnimation()
    {
        if (VisualRoot == null || !IsVisible || _visibilityAncestors.Any(static ancestor => !ancestor.IsVisible))
        {
            StopAnimation();
            return;
        }

        if (_spinning != null || ElementComposition.GetElementVisual(this) is not {} visual)
            return;

        ScalarKeyFrameAnimation rotation = visual.Compositor.CreateScalarKeyFrameAnimation();
        rotation.InsertKeyFrame(0.0f, 0.0f);
        rotation.InsertKeyFrame(1.0f, (float)Math.Tau, new LinearEasing());
        rotation.Duration = RevolutionDuration;
        rotation.IterationBehavior = AnimationIterationBehavior.Forever;
        visual.CenterPoint = new Vector3D(Bounds.Width / 2.0d, Bounds.Height / 2.0d, 0.0d);
        visual.StartAnimation(RotationProperty, rotation);
        _spinning = visual;
    }

    private void StopAnimation()
    {
        _spinning?.StopAnimation(RotationProperty);
        _spinning = null;
    }
}