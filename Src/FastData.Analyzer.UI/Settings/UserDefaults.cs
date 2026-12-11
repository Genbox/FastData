using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Analyzer.UI.Features.Distribution;

namespace Genbox.FastData.Analyzer.UI.Settings;

/// <summary>
/// Defaults chosen in the Settings dialog. Each null value means "use the application default" (appsettings.json, or the automatic
/// choice for segment size and histogram buckets, and MSB-first bit display).
/// </summary>
internal sealed class UserDefaults
{
    /// <summary>Fixed segment size for newly scanned files; null uses the size recommended for each file.</summary>
    public int? SegmentSize { get; set; }

    public double? MergeThreshold { get; set; }

    /// <summary>Fixed histogram bucket count; null chooses the count automatically.</summary>
    public int? BucketCount { get; set; }

    /// <summary>Bit map and bit-position chart order.</summary>
    public bool? MostSignificantBitFirst { get; set; }

    public int? BenchmarkSampleCount { get; set; }
    public int? BenchmarkTimeoutSeconds { get; set; }

    /// <summary>
    /// Replaces out-of-range values, which a hand-edited settings file can contain, with their defaults. Segment size and bucket count
    /// fall back to automatic selection; the other values are always set in the result.
    /// </summary>
    internal ResolvedUserDefaults Resolve(AnalyzerDefaults defaults) => new ResolvedUserDefaults
    {
        SegmentSize = SegmentSize is {} size && size >= SegmentAnalysisConfig.MinimumSegmentSize && size <= SegmentPlanner.MaximumSegmentSize ? size : null,
        MergeThreshold = MergeThreshold is >= 0.0d and <= 1.0d ? MergeThreshold.Value : defaults.MergeThreshold,
        BucketCount = BucketCount is >= 1 and <= DistributionBucketCountSelector.MaxDistributionBucketCount ? BucketCount : null,
        MostSignificantBitFirst = MostSignificantBitFirst ?? true,
        BenchmarkSampleCount = BenchmarkSampleCount is >= 1 and <= AnalyzerDefaults.MaximumBenchmarkSampleCount ? BenchmarkSampleCount.Value : defaults.BenchmarkSampleCount,
        BenchmarkTimeoutSeconds = BenchmarkTimeoutSeconds is >= 1 and <= AnalyzerDefaults.MaximumBenchmarkTimeoutSeconds ? BenchmarkTimeoutSeconds.Value : defaults.BenchmarkTimeoutSeconds
    };
}