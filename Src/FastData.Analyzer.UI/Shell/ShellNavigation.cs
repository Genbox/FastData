using Avalonia;
using Avalonia.Controls;

namespace Genbox.FastData.Analyzer.UI.Shell;

/// <summary>The side navigation: a tab strip laid out as a vertical rail, with <see cref="PaneHeader" /> above the entries.</summary>
internal sealed class ShellNavigation : TabControl
{
    public static readonly StyledProperty<object?> PaneHeaderProperty = AvaloniaProperty.Register<ShellNavigation, object?>(nameof(PaneHeader));

    public object? PaneHeader { get => GetValue(PaneHeaderProperty); set => SetValue(PaneHeaderProperty, value); }
}