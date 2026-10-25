using Genbox.FastData.Analyzer.Segments;
using Genbox.FastData.Analyzer.Shared;

namespace Genbox.FastData.Analyzer.Tests.Misc;

internal static class AnalysisTestConfig
{
    public static readonly SegmentAnalysisConfig DefaultAnalysis = new SegmentAnalysisConfig
    {
        SegmentSize = DataGenerator.SegmentSize,
        MaxDegreeOfParallelism = 1
    };

    public static readonly SegmentAnalysisConfig ParallelAnalysis = DefaultAnalysis with
    {
        MinValuesForParallelAnalysis = 0,
        MaxDegreeOfParallelism = 2
    };

    public static readonly SegmentMergeConfig DefaultMerge = new SegmentMergeConfig();
    public static readonly SegmentMergeConfig ZeroMergeThreshold = DefaultMerge with { MergeThreshold = 0.0d };
}