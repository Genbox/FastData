using System.Diagnostics.CodeAnalysis;
using Avalonia.Platform;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using SkiaSharp;

namespace Genbox.FastData.Analyzer.UI.Presentation.Charts;

/// <summary>Makes chart text use the same bundled typeface as the rest of the UI.</summary>
internal static class ChartTypography
{
    [SuppressMessage("Code Smell", "S1075:URIs should not be hardcoded", Justification = "The URI identifies a bundled Avalonia assembly resource, not an external location.")]
    private static readonly Uri UiFontUri = new Uri("avares://Genbox.FastData.Analyzer.UI/Assets/Fonts/IBMPlexSans-Regular.ttf");
    private static bool _registered;

    public static void Register()
    {
        if (_registered)
            return;

        using Stream stream = AssetLoader.Open(UiFontUri);
        SKTypeface? typeface = SKTypeface.FromStream(stream);

        if (typeface != null)
            LiveCharts.Configure(settings => settings.HasTextSettings(new TextSettings { DefaultTypeface = typeface }));

        _registered = true;
    }
}