using Genbox.FastData.Enums;

namespace Genbox.FastData.Config;

/// <summary>Base configuration shared by numeric and string data generation.</summary>
public abstract record DataConfig
{
    /// <summary>Gets or sets the configuration that controls which structures are available and their limits.</summary>
    public StructureConfig StructureConfig { get; init; } = StructureConfig.Default;

    /// <summary>Gets or sets the configuration that controls early-exit behavior.</summary>
    public EarlyExitConfig EarlyExitConfig { get; init; } = EarlyExitConfig.Default;

    /// <summary>Gets or sets a value indicating whether membership lookups may use an approximate Bloom filter that can return false positives.</summary>
    public bool AllowApproximation { get; init; }

    /// <summary>Gets or sets generated data-structure capabilities required by the caller.</summary>
    public StructureCapability RequiredCapability { get; init; }

    /// <summary>Gets or sets the structure type to create instead of selecting one automatically, or <see cref="StructureType.Auto" /> for automatic selection. Explicit <see cref="StructureType.BloomFilter" /> selection also requires <see cref="AllowApproximation" />.</summary>
    public StructureType StructureTypeOverride { get; init; } = StructureType.Auto;

    /// <summary>Gets or sets a value indicating whether data structures use the smallest possible internal data types to reduce memory.</summary>
    public bool TypeReductionEnabled { get; init; } = true;

    /// <summary>Gets or sets a value indicating whether duplicate keys throw an exception.</summary>
    public bool ThrowOnDuplicates { get; init; } = true;

    /// <summary>Gets advanced settings used to fine-tune individual data structures.</summary>
    public StructureSettings StructureSettings { get; init; } = StructureSettings.Default;
}