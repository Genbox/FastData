using System.Diagnostics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Internal.Structures;

internal sealed class BloomFilterStructure<TKey, TValue> : IStructure<TKey, TValue, BloomFilterContext>
{
    private const int BitsPerKey = 10;
    private readonly HashData _hashData;

    internal BloomFilterStructure(HashData hashData)
    {
        _hashData = hashData;
    }

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        int words = GetWordCount(keys.Length);
        return new StructureInfo(StructureCapability.Membership)
        {
            // There is no key comparison after the bit test, so a NaN query could otherwise hit by chance.
            MandatoryExits = typeof(TKey) == typeof(float) || typeof(TKey) == typeof(double) ? [new NaNEarlyExit()] : [],
            Dimensions = [("words", words)],
            OverheadBytes = (long)words * sizeof(ulong)
        };
    }

    public BloomFilterContext Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        Debug.Assert(!keys.IsEmpty, "BloomFilterStructure requires at least one key.");
        Debug.Assert(_hashData.HashCodes.Length == keys.Length, "BloomFilterStructure requires one hash code per key.");

        int capacity = keys.Length;
        int length = GetWordCount(capacity);
        BucketIndex bucketIndex = new BucketIndex(length);
        ulong[] bitset = new ulong[length];
        ulong[] hashCodes = _hashData.HashCodes;

        for (int i = 0; i < capacity; i++)
        {
            ulong hash = hashCodes[i];
            int index = bucketIndex.Get(hash);

            // Power-of-two word indices use low hash bits; reusing them for probes makes masks depend on the word index.
            uint shift1 = unchecked((uint)(hash >> 32) & 63u);
            uint shift2 = unchecked((uint)(hash >> 38) & 63u);
            ulong mask = (1UL << (int)shift1) | (1UL << (int)shift2);
            bitset[index] |= mask;
        }

        return new BloomFilterContext(bitset);
    }

    private int GetWordCount(int count) => _hashData.GetModuloLength(checked((count * BitsPerKey) + 63) / 64);
}