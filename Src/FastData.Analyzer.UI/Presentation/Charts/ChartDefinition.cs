using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;

namespace Genbox.FastData.Analyzer.UI.Presentation.Charts;

internal sealed record ChartDefinition(ISeries[] Series, Axis[] XAxes, Axis[] YAxes, RectangularSection[]? Sections = null);