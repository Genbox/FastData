using Avalonia;
using Avalonia.Controls.Primitives;

namespace Genbox.FastData.Analyzer.UI.Presentation.Controls;

/// <summary>A labelled statistic with an optional detail line.</summary>
internal sealed class StatCard : TemplatedControl
{
    public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<StatCard, string?>(nameof(Label));
    public static readonly StyledProperty<string?> DisplayValueProperty = AvaloniaProperty.Register<StatCard, string?>(nameof(DisplayValue));
    public static readonly StyledProperty<string?> ValueToolTipProperty = AvaloniaProperty.Register<StatCard, string?>(nameof(ValueToolTip));
    public static readonly StyledProperty<string?> DetailProperty = AvaloniaProperty.Register<StatCard, string?>(nameof(Detail));

    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string? DisplayValue
    {
        get => GetValue(DisplayValueProperty);
        set => SetValue(DisplayValueProperty, value);
    }

    public string? ValueToolTip
    {
        get => GetValue(ValueToolTipProperty);
        set => SetValue(ValueToolTipProperty, value);
    }

    public string? Detail
    {
        get => GetValue(DetailProperty);
        set => SetValue(DetailProperty, value);
    }
}