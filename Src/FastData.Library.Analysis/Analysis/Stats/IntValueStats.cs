using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

/// <summary>Describes the endpoints and size of an integer input.</summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct IntValueStats<T>(T Min, T Max, decimal Mean, decimal Median, int Count);