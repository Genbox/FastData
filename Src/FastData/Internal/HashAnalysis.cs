namespace Genbox.FastData.Internal;

// Hash functions and codes are shared independently of table sizing.
internal abstract class HashAnalysis(ulong[] hashCodes)
{
    internal ulong[] HashCodes { get; } = hashCodes;
}