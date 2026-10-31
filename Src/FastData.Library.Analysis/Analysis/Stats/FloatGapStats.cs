using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

/// <summary>Describes adjacent gaps after the input range has been mapped to stable coordinates in [0, 1].</summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct FloatGapStats(double Min, double Max, double First, double Last, double Mean, double Variance, double Entropy, double NormalizedEntropy, double MonotonicConsistency)
{
    public double StandardDeviation => Math.Sqrt(Variance);
    public double CoefficientOfVariation => Mean == 0.0d ? 0.0d : StandardDeviation / Mean;
}