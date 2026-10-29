namespace Genbox.FastData.Analyzer.Execution;

internal sealed record BenchmarkTimingStatistics(double MedianNanoseconds, double MinimumNanoseconds, double MaximumNanoseconds, double MeanNanoseconds, double StandardDeviationNanoseconds, int SampleCount, long QueriesPerSample)
{
    internal double NanosecondsPerQuery => MedianNanoseconds / QueriesPerSample;
}