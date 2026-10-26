namespace Genbox.FastData.Config;

/// <summary>Configures advanced settings for generated data structures.</summary>
public sealed record StructureSettings
{
    /// <summary>Gets the default structure settings.</summary>
    public static StructureSettings Default { get; } = new StructureSettings();

    /// <summary>Hash-table capacity multiplier.</summary>
    public float HashTableCapacityFactor { get; init; } = 1f;

    /// <summary>Whether to optimize hash-table bucket counts.</summary>
    public bool OptimizeHashTableBucketSize { get; init; } = true;

    /// <summary>Whether to round modulo divisors to a power of two.</summary>
    public bool RoundModuloToPowerOfTwo { get; init; } = true;

    /// <summary>Maximum relative overhead allowed when rounding modulo divisors.</summary>
    public float RoundModuloToPowerOfTwoThreshold { get; init; } = 0.125f;

    /// <summary>Elias-Fano skip-index sampling interval.</summary>
    public int EliasFanoSkipQuantum { get; init; } = 128;

    /// <summary>Maximum value-range multiplier for dense integral structures.</summary>
    public float DenseIntegralValueMaxRangeFactor { get; init; } = 2f;

    /// <summary>Error tolerance of PGM leaf segments.</summary>
    public int PgmEpsilon { get; init; } = 64;

    /// <summary>Error tolerance of recursive PGM levels.</summary>
    public int PgmEpsilonRecursive { get; init; } = 4;
}