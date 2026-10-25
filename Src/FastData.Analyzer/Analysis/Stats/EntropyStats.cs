using System.Runtime.InteropServices;
using Genbox.FastData.Analyzer.Analysis.Enums;

namespace Genbox.FastData.Analyzer.Analysis.Stats;

[StructLayout(LayoutKind.Auto)]
public readonly record struct EntropyStats(double EntropyEstimate, double NormalizedEntropy, EntropyEstimationMode Mode);