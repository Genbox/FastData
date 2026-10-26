using JetBrains.Annotations;

namespace Genbox.FastData.Config.Analysis;

/// <summary>Configures the segment generators used to build string-hash candidates.</summary>
[PublicAPI]
public sealed record SegmentGeneratorConfig
{
    /// <summary>Gets the default configuration.</summary>
    public static SegmentGeneratorConfig Default { get; } = new SegmentGeneratorConfig();

    /// <summary>Options for delta-map based segment generation.</summary>
    public DeltaGeneratorConfig? DeltaGeneratorConfig { get; init; } = DeltaGeneratorConfig.Default;

    /// <summary>Options for exhaustive prefix and suffix segment generation.</summary>
    public BruteForceGeneratorConfig? BruteForceGeneratorConfig { get; init; } = BruteForceGeneratorConfig.Default;

    /// <summary>Options for prefix and suffix edge-gram segment generation.</summary>
    public EdgeGramGeneratorConfig? EdgeGramGeneratorConfig { get; init; } = EdgeGramGeneratorConfig.Default;

    /// <summary>Options for full-tail segment generation from every left-aligned offset.</summary>
    public OffsetGeneratorConfig? OffsetGeneratorConfig { get; init; } = OffsetGeneratorConfig.Default;
}