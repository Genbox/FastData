using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using SkiaSharp;

namespace Genbox.FastData.Analyzer.UI.Presentation.Charts;

/// <summary>Publishes <see cref="AnalyzerChartPalette" /> as theme brushes, so legends drawn in XAML use exactly the colors the charts draw with.</summary>
/// <remarks>Keys are <c>AnalyzerChart{Role}Brush</c>, for example <c>AnalyzerChartValueBrush</c>.</remarks>
internal static class ChartPaletteResources
{
    public static void Register(IResourceDictionary resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        resources.ThemeDictionaries[ThemeVariant.Light] = Create(AnalyzerChartPalette.Light);
        resources.ThemeDictionaries[ThemeVariant.Dark] = Create(AnalyzerChartPalette.Dark);
    }

    private static ResourceDictionary Create(AnalyzerChartPalette palette) => new ResourceDictionary
    {
        ["AnalyzerChartLabelBrush"] = ToBrush(palette.LabelColor),
        ["AnalyzerChartGridBrush"] = ToBrush(palette.GridColor),
        ["AnalyzerChartBoundaryBrush"] = ToBrush(palette.BoundaryColor),
        ["AnalyzerChartValueBrush"] = ToBrush(palette.ValueColor),
        ["AnalyzerChartCdfBrush"] = ToBrush(palette.CdfColor),
        ["AnalyzerChartEntropyBrush"] = ToBrush(palette.EntropyColor),
        ["AnalyzerChartDeltaBrush"] = ToBrush(palette.DeltaColor),
        ["AnalyzerChartPopcountBrush"] = ToBrush(palette.PopcountColor)
    };

    private static ImmutableSolidColorBrush ToBrush(SKColor color) => new ImmutableSolidColorBrush(Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue));
}