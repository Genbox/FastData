using Genbox.FastData.Internal.Abstracts;
using JetBrains.Annotations;

namespace Genbox.FastData.Config.Analysis;

/// <summary>Configures string-hash analysis that first selects the reads that distinguish the keys and then searches for the cheapest way to mix them.</summary>
[PublicAPI]
public sealed record ProjectionAnalyzerConfig : IAnalyzerConfig
{
    /// <summary>Gets the default configuration.</summary>
    public static ProjectionAnalyzerConfig Default { get; } = new ProjectionAnalyzerConfig();

    /// <summary>Gets or sets the maximum number of fixed-position reads a hash may combine. The key length does not count as a read.</summary>
    public int MaxReads { get; init; } = 3;

    /// <summary>Gets or sets the maximum number of read positions considered from each end of the keys.</summary>
    public int MaxPositions { get; init; } = 32;

    /// <summary>Gets or sets a value indicating whether key length may contribute to the hash.</summary>
    public bool IncludeLength { get; init; } = true;

    /// <summary>Gets or sets a value indicating whether a hash over the whole input is added when the fixed reads cannot tell every key apart.</summary>
    public bool IncludeWholeInput { get; init; } = true;

    /// <summary>Gets or sets the maximum number of multiplier constants tried when a cheaper finalizer leaves collisions.</summary>
    public int MaxMultipliers { get; init; } = 256;
}