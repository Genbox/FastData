using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

/// <summary>Distribution summary for the gaps between consecutive sorted integer values.</summary>
/// <param name="Min">The smallest observed gap.</param>
/// <param name="Max">The largest observed gap.</param>
/// <param name="First">The first observed gap.</param>
/// <param name="Last">The last observed gap.</param>
/// <param name="Mean">The mean gap size.</param>
/// <param name="Variance">The variance of the gap sizes.</param>
/// <param name="Count">The number of observed gaps.</param>
/// <param name="EntropyStats">Exact or bounded-memory hashed-bucket Shannon entropy statistics for the observed gaps.</param>
/// <param name="DeltaBitEntropy">Measures one-bit variation across gap bit positions.</param>
/// <param name="DeltaBitCounts">Per-bit-position counts used to compute <paramref name="DeltaBitEntropy" />.</param>
/// <param name="RepeatedGapRunCount">Final count of all repeated-gap runs, including a run ending at the final gap.</param>
/// <param name="RepeatedGapCount">Final number of gaps in repeated-gap runs, including a run ending at the final gap.</param>
/// <param name="DominantCycleLength">The shortest gap cycle (period >= 2) with the highest repeat ratio; 0 when no credible cycle exists.</param>
/// <param name="CycleMatchRatio">Fraction of gaps that repeat the gap one dominant-cycle-length earlier (1 = perfectly periodic).</param>
/// <param name="AdjacentMatchRatio">Fraction of gaps equal to their immediate predecessor; near 1 means linear/piecewise, not periodic.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct IntGapStats(ulong Min, ulong Max, ulong First, ulong Last, double Mean, double Variance, int Count, EntropyStats EntropyStats, double DeltaBitEntropy, ReadOnlyMemory<int> DeltaBitCounts, int RepeatedGapRunCount, int RepeatedGapCount, int DominantCycleLength, double CycleMatchRatio, double AdjacentMatchRatio)
{
    public double StandardDeviation => Math.Sqrt(Variance);
    public double CoefficientOfVariation => Mean > 0.0d ? StandardDeviation / Mean : 0.0d;
    public double Entropy => EntropyStats.EntropyEstimate;
    public double NormalizedEntropy => EntropyStats.NormalizedEntropy;
    public bool IsArithmeticProgression => Min == Max;
}