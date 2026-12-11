namespace Genbox.FastData.Analyzer.UI.Benchmarking;

internal sealed record BenchmarkWorkloadSpec(BenchmarkWorkloadKind Kind, int? QueryCount = null, double HitRatio = 0.5, ulong Seed = 0x6A09_E667_F3BC_C909UL);