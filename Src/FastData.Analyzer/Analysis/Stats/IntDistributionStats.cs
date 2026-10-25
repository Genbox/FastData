using System.Runtime.InteropServices;

namespace Genbox.FastData.Analyzer.Analysis.Stats;

[StructLayout(LayoutKind.Auto)]
public readonly record struct IntDistributionStats(double Entropy, double NormalizedEntropy, double MaximumQuantileDeviation, double OccupancyDispersion);