namespace Genbox.FastData.Analyzer.UI.Settings;

internal sealed class ResolvedUserDefaults
{
    public int? SegmentSize { get; init; }
    public int? BucketCount { get; init; }
    public double MergeThreshold { get; init; }
    public bool MostSignificantBitFirst { get; init; }
    public int BenchmarkSampleCount { get; init; }
    public int BenchmarkTimeoutSeconds { get; init; }
}