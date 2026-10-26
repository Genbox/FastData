using JetBrains.Annotations;

namespace Genbox.FastData.Config.Analysis;

/// <summary>Configures full-tail segment generation from each left-aligned offset.</summary>
[PublicAPI]
public sealed record OffsetGeneratorConfig
{
    /// <summary>Gets the default configuration.</summary>
    public static OffsetGeneratorConfig Default { get; } = new OffsetGeneratorConfig();
}