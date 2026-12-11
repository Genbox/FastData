namespace Genbox.FastData.Analyzer.UI.Settings;

/// <summary>The application defaults the Settings dialog falls back to and restores.</summary>
internal sealed record AnalyzerDefaults(int SegmentSize, double MergeThreshold, int BucketCount, int BenchmarkSampleCount, int BenchmarkTimeoutSeconds)
{
    internal const int MaximumBenchmarkSampleCount = 1000;
    internal const int MaximumBenchmarkTimeoutSeconds = 3600;
}