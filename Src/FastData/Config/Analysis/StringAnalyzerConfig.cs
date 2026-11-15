using JetBrains.Annotations;

namespace Genbox.FastData.Config.Analysis;

/// <summary>Configures string-hash analysis.</summary>
[PublicAPI]
public sealed record StringAnalyzerConfig
{
    /// <summary>Gets the default configuration.</summary>
    public static StringAnalyzerConfig Default { get; } = new StringAnalyzerConfig();

    /// <summary>Gets whether the default hash competes with configured analyzers.</summary>
    public bool IncludeDefaultHash { get; init; } = true;

    /// <summary>Gets or sets the maximum percentage increase over the fewest collisions allowed when comparing hash speed. Defaults to 5. Zero admits only candidates with the fewest collisions.</summary>
    public uint CollisionTolerancePercent { get; init; } = 5;

    /// <summary>Gets or sets the number of iterations used to benchmark string-hash candidates within the configured collision tolerance. Set to <c>0</c> to select by fitness among candidates with the fewest collisions, without benchmarking.</summary>
    public int BenchmarkIterations { get; init; } = 1000;

    /// <summary>Gets or sets how the best candidate is chosen. <see cref="StringHashSelection.CostModel" /> ignores <see cref="BenchmarkIterations" />.</summary>
    public StringHashSelection Selection { get; init; } = StringHashSelection.Benchmark;

    /// <summary>Gets or sets projection analyzer options, or <see langword="null" /> to disable that analyzer. Disabled by default.</summary>
    public ProjectionAnalyzerConfig? ProjectionAnalyzerConfig { get; init; }

    /// <summary>Gets or sets position-and-length analyzer options, or <see langword="null" /> to disable that analyzer.</summary>
    public PositionLengthAnalyzerConfig? PositionLengthAnalyzerConfig { get; init; } = PositionLengthAnalyzerConfig.Default;

    /// <summary>Gets or sets brute-force analyzer options, or <see langword="null" /> to disable that analyzer.</summary>
    public BruteForceAnalyzerConfig? BruteForceAnalyzerConfig { get; init; } = BruteForceAnalyzerConfig.Default;

    /// <summary>Gets or sets genetic analyzer options, or <see langword="null" /> to disable that analyzer.</summary>
    public GeneticAnalyzerConfig? GeneticAnalyzerConfig { get; init; } = GeneticAnalyzerConfig.Default;

    /// <summary>Gets or sets gperf analyzer options, or <see langword="null" /> to disable that analyzer.</summary>
    public GPerfAnalyzerConfig? GPerfAnalyzerConfig { get; init; } = GPerfAnalyzerConfig.Default;

    /// <summary>Gets or sets the segment-generation options shared by string-hash analyzers.</summary>
    public SegmentGeneratorConfig SegmentGeneratorConfig { get; init; } = SegmentGeneratorConfig.Default;
}