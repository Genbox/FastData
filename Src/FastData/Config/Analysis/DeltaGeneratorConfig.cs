using JetBrains.Annotations;

namespace Genbox.FastData.Config.Analysis;

/// <summary>Configures segment generation from runs in the input delta map.</summary>
[PublicAPI]
public sealed record DeltaGeneratorConfig
{
    /// <summary>Gets the default configuration.</summary>
    public static DeltaGeneratorConfig Default { get; } = new DeltaGeneratorConfig();

    /// <summary>Maximum segment length emitted from each delta run. A value of <c>-1</c> keeps generated segments within the shortest encoded key length; positive values allow segments beyond it.</summary>
    public int MaxSegmentLength
    {
        get;
        init
        {
            if (value is < -1 or 0)
                throw new ArgumentOutOfRangeException(nameof(value), value, "Max segment length must be -1 or greater than zero.");

            field = value;
        }
    } = -1;
}