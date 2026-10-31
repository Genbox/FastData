using System.ComponentModel.DataAnnotations;

namespace Genbox.FastData.Library.Analysis.Segments;

public sealed record SegmentAnalysisConfig
{
    /// <summary>The minimum remainder size that creates a separate tail segment.</summary>
    public const int MinimumSegmentSize = 256;

    /// <summary>The number of values per fixed-size segment during segment analysis.</summary>
    [Range(MinimumSegmentSize, int.MaxValue)]
    public int SegmentSize { get; init; } = 4096;

    /// <summary>The maximum number of threads used for parallel segment analysis. -1 lets the runtime choose.</summary>
    [Range(-1, 256)]
    [DeniedValues(0)]
    public int MaxDegreeOfParallelism { get; init; } = -1;

    /// <summary>The minimum number of values required before segment analysis runs in parallel.</summary>
    [Range(0, int.MaxValue)]
    public int MinValuesForParallelAnalysis { get; init; } = 65536;
}