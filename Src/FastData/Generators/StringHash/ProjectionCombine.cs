namespace Genbox.FastData.Generators.StringHash;

/// <summary>How a new value is folded into the running hash.</summary>
internal enum ProjectionCombine : byte
{
    /// <summary>rotl(hash, parameter) ^ value. A parameter of zero is a plain xor.</summary>
    XorRotate,

    /// <summary>(hash * parameter) ^ value.</summary>
    MultiplyXor
}