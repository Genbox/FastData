using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

[StructLayout(LayoutKind.Auto)]
public readonly record struct IntDistributionStats(double Entropy, double NormalizedEntropy, double MaximumQuantileDeviation, double OccupancyDispersion);