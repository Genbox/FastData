using System.Numerics;
using System.Runtime.CompilerServices;

namespace Genbox.FastData.Internal.Misc;

internal static class NumericHashing
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong[] Compute<TKey, THash>(ReadOnlySpan<TKey> keys, bool hasZero)
        where TKey : INumber<TKey>
        where THash : struct, INumericHash
    {
        bool normalizeZero = hasZero && !NumericType<TKey>.IsInteger;
        ulong[] hashes = new ulong[keys.Length];
        for (int i = 0; i < keys.Length; i++)
            hashes[i] = THash.Hash(DefaultNumericHash.Normalize(keys[i], normalizeZero));

        return hashes;
    }
}