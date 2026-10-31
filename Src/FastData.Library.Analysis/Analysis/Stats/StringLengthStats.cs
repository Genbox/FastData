using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

/// <summary>Distribution summary for one string-length representation.</summary>
/// <param name="Min">The minimum per-value length.</param>
/// <param name="Max">The maximum per-value length.</param>
/// <param name="Total">The sum of all per-value lengths.</param>
/// <param name="Count">The number of values.</param>
/// <param name="Frequencies">Sorted frequencies for each observed length.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct StringLengthStats(long Min, long Max, long Total, int Count, ReadOnlyMemory<StringLengthFrequency> Frequencies)
{
    public double Average => Count == 0 ? 0.0d : Total / (double)Count;
}