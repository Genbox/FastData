using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

/// <summary>Describes maximal runs of consecutive integer keys, where each neighboring gap is one.</summary>
/// <param name="Min">The shortest run length.</param>
/// <param name="Max">The longest run length.</param>
/// <param name="Mean">The mean run length.</param>
/// <param name="Variance">The variance of the run lengths.</param>
/// <param name="Count">The number of runs.</param>
/// <param name="Entropy">Shannon entropy of the contiguous-run length frequency distribution.</param>
/// <param name="ValuesInMultiValueRanges">The number of values in runs longer than one.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct IntRangeStats(int Min, int Max, double Mean, double Variance, int Count, double Entropy, int ValuesInMultiValueRanges)
{
    public double StandardDeviation => Math.Sqrt(Variance);
    public double NormalizedEntropy => MathHelper.NormalizeEntropy(Entropy, Count);
}