namespace Genbox.FastData.Generators.Contexts.Misc;

/// <summary>Represents a single segment in a PGM index level. Maps keys to approximate positions via a linear model: pos = slope * (key - Key) + intercept.</summary>
/// <remarks>
/// Construction stores a binary32 slope and a nonnegative integer intercept. Floating-point keys
/// use ordered bit coordinates for prediction. IR lowering encodes the slope as a Q0.64 coefficient.
/// </remarks>
public readonly record struct PgmSegment<T>
{
    /// <summary>Initializes a PGM segment.</summary>
    /// <param name="key">The first key indexed by the segment.</param>
    /// <param name="slope">The slope of the linear model.</param>
    /// <param name="intercept">The non-negative intercept of the linear model.</param>
    public PgmSegment(T key, float slope, int intercept)
    {
        Key = key;
        Slope = slope;
        Intercept = intercept;
    }

    /// <summary>Gets the first key that this segment indexes.</summary>
    public T Key { get; }

    /// <summary>Gets the slope of the linear model.</summary>
    public float Slope { get; }

    /// <summary>Gets the intercept of the linear model. Always non-negative by construction.</summary>
    public int Intercept { get; }
}