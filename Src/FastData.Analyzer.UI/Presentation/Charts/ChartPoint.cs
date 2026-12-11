using System.Runtime.InteropServices;

namespace Genbox.FastData.Analyzer.UI.Presentation.Charts;

[StructLayout(LayoutKind.Auto)]
internal readonly record struct ChartPoint(double Index, double Value, string? ExactValue = null);