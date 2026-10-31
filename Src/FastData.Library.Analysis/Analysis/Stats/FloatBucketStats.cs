using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

/// <summary>Describes occupancy of continuous equal-width buckets across the observed floating-point range.</summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct FloatBucketStats(double Entropy, double NormalizedEntropy, double MaximumQuantileDeviation, double OccupancyDispersion);