using Genbox.FastData.Config.Analysis;

namespace Genbox.FastData.Config;

/// <summary>Configuration for generating string-key lookup structures.</summary>
public sealed record StringDataConfig : DataConfig
{
    /// <summary>Gets or sets a value indicating whether ASCII string keys are compared case-insensitively.</summary>
    public bool IgnoreCase { get; init; }

    /// <summary>Gets or sets the string-hash analyzer configuration, or <see langword="null" /> to disable analysis.</summary>
    public StringAnalyzerConfig? StringAnalyzerConfig { get; init; }
}