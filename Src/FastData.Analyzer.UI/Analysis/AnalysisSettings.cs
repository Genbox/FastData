using System.Runtime.InteropServices;

namespace Genbox.FastData.Analyzer.UI.Analysis;

/// <summary>The concrete value type and segment size captured for one analysis.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct AnalysisSettings(TypeCode DataType, int SegmentSize);