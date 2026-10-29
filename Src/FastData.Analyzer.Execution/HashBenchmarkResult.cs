namespace Genbox.FastData.Analyzer.Execution;

internal sealed record HashBenchmarkResult(BenchmarkTimingStatistics Baseline, BenchmarkTimingStatistics Timing, double CorrectedNanosecondsPerKey, int KeyCount);