namespace Genbox.FastData.Analyzer.Execution;

internal sealed record BenchmarkExecutionResult(int QueryCount, int ActualFoundCount, int FalsePositiveCount, BenchmarkTimingStatistics Baseline, BenchmarkTimingStatistics Timing, double CorrectedNanosecondsPerQuery, double AverageNanosecondsPerQuery, HashBenchmarkResult? Hash = null);