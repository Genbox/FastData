using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

/// <summary>Ordinal endpoint bounds and count for an analyzed prepared string key set.</summary>
/// <param name="Min">The first value in ordinal order.</param>
/// <param name="Max">The last value in ordinal order.</param>
/// <param name="Count">The number of prepared values.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct StringValueStats(string Min, string Max, int Count);