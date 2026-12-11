using SkiaSharp;

namespace Genbox.FastData.Analyzer.UI.Presentation.Charts;

internal sealed record AnalyzerChartPalette(SKColor LabelColor, SKColor GridColor, SKColor BoundaryColor)
{
    public SKColor ValueColor { get; init; }
    public SKColor CdfColor { get; init; }
    public SKColor EntropyColor { get; init; }
    public SKColor DeltaColor { get; init; }
    public SKColor PopcountColor { get; init; }

    public static AnalyzerChartPalette Light { get; } = new AnalyzerChartPalette(new SKColor(75, 85, 99),
        new SKColor(212, 217, 225),
        new SKColor(75, 85, 99))
    {
        ValueColor = new SKColor(0, 108, 145),
        CdfColor = new SKColor(65, 110, 30),
        EntropyColor = new SKColor(145, 98, 0),
        DeltaColor = new SKColor(155, 65, 0),
        PopcountColor = new SKColor(112, 52, 170)
    };

    public static AnalyzerChartPalette Dark { get; } = new AnalyzerChartPalette(new SKColor(184, 192, 204),
        new SKColor(48, 55, 70),
        new SKColor(184, 192, 204))
    {
        ValueColor = new SKColor(76, 201, 240),
        CdfColor = new SKColor(144, 190, 109),
        EntropyColor = new SKColor(249, 199, 79),
        DeltaColor = new SKColor(248, 150, 30),
        PopcountColor = new SKColor(180, 130, 240)
    };
}