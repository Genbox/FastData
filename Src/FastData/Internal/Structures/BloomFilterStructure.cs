using System.Diagnostics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Structures;

internal sealed class BloomFilterStructure<TKey, TValue> : IStructure<TKey, TValue, BloomFilterContext>
{
    private const int BitsPerKey = 10;
    private readonly HashData _hashData;

    internal BloomFilterStructure(HashData hashData)
    {
        _hashData = hashData;
    }

    public StructureCapability SupportedCapabilities => StructureCapability.Membership;

    public BloomFilterContext Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        Debug.Assert(!keys.IsEmpty, "BloomFilterStructure requires at least one key.");
        Debug.Assert(_hashData.HashCodes.Length == keys.Length, "BloomFilterStructure requires one hash code per key.");

        int capacity = keys.Length;
        int bits = checked(capacity * BitsPerKey);

        int length = _hashData.GetModuloLength((bits + 63) / 64);
        ulong[] bitset = new ulong[length];
        ulong[] hashCodes = _hashData.HashCodes;

        for (int i = 0; i < capacity; i++)
        {
            ulong hash = hashCodes[i];
            int index = (int)(hash % (uint)length);
            // Power-of-two word indices use low hash bits; reusing them for probes makes masks depend on the word index.
            uint shift1 = unchecked((uint)(hash >> 32) & 63u);
            uint shift2 = unchecked((uint)(hash >> 38) & 63u);
            ulong mask = (1UL << (int)shift1) | (1UL << (int)shift2);
            bitset[index] |= mask;
        }

        return new BloomFilterContext(bitset);
    }

    public IEnumerable<IEarlyExit> GetMandatoryExits() => [];
}