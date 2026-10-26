using JetBrains.Annotations;

namespace Genbox.FastData.Config.Analysis;

/// <summary>Configures prefix and suffix edge-gram segment generation.</summary>
[PublicAPI]
public sealed record EdgeGramGeneratorConfig
{
    /// <summary>Gets the default configuration.</summary>
    public static EdgeGramGeneratorConfig Default { get; } = new EdgeGramGeneratorConfig();

    /// <summary>Maximum segment length emitted by the generator.</summary>
    public int MaxSegmentLength
    {
        get;
        init
        {
            if (value <= 0)
                throw new ArgumentOutOfRangeException(nameof(value), value, "Max segment length must be greater than zero.");

            field = value;
        }
    } = 8;
}