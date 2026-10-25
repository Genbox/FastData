using System.Runtime.InteropServices;

namespace Genbox.FastData.Analyzer.Analysis.Stats;

[StructLayout(LayoutKind.Auto)]
public readonly record struct FloatValueStats<T>(T Min, T Max, double Mean, double Median, int Count);