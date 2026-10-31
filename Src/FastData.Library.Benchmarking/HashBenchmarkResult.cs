namespace Genbox.FastData.Library.Benchmarking;

internal sealed record HashBenchmarkResult(BenchmarkTimingStatistics Baseline, BenchmarkTimingStatistics Timing, double CorrectedNanosecondsPerKey, int KeyCount);