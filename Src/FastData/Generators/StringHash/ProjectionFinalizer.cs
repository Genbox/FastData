namespace Genbox.FastData.Generators.StringHash;

/// <summary>How the combined value is spread before the table reduces it.</summary>
internal enum ProjectionFinalizer : byte
{
    /// <summary>The combined value is the hash.</summary>
    None,

    /// <summary>hash ^ (hash >> parameter).</summary>
    XorShift,

    /// <summary>hash *= parameter; hash ^= hash >> 32. Bijective, so distinct inputs keep distinct 64-bit hashes. Differences in the upper bits of the input do not reach the low bits.</summary>
    MultiplyFold,

    /// <summary>hash ^= hash >> 32; hash *= parameter; hash ^= hash >> 32. Bijective, and every input bit can reach the low bits.</summary>
    FoldMultiplyFold,

    /// <summary>The 64-bit Murmur3 finalizer.</summary>
    Avalanche
}