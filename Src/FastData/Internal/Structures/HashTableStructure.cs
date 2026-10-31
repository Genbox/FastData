using System.Diagnostics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.Contexts.Misc;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Internal.Structures;

internal sealed class HashTableStructure<TKey, TValue> : IStructure<TKey, TValue, HashTableContext<TKey, TValue>>
{
    private readonly HashData _hashData;
    private readonly bool _usesIdentityHash;

    internal HashTableStructure(HashData hashData, bool usesIdentityHash)
    {
        _hashData = hashData;
        _usesIdentityHash = usesIdentityHash;
    }

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        int hashSize = _usesIdentityHash ? 0 : sizeof(ulong);
        return new StructureInfo(StructureCapability.Membership | StructureCapability.KeyValueLookup | StructureCapability.Enumeration)
        {
            Dimensions = [("buckets", _hashData.TableSize), ("entries", keys.Length)],
            OverheadBytes = ((long)_hashData.TableSize * sizeof(int)) + ((long)keys.Length * (sizeof(int) + hashSize)),
            KeySlots = keys.Length,
            IsEstimate = true,
            Note = "Upper estimate before index and hash type reduction."
        };
    }

    public HashTableContext<TKey, TValue> Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        Debug.Assert(!keys.IsEmpty, "HashTableStructure requires at least one key.");
        Debug.Assert(values.IsEmpty || values.Length == keys.Length, "HashTableStructure requires value count to match key count when values are present.");
        Debug.Assert(_hashData.CapacityFactor > 0, "HashTableStructure requires a positive capacity factor.");
        Debug.Assert(_hashData.HashCodes.Length >= keys.Length, "HashTableStructure requires one hash code per key.");
        Debug.Assert(_hashData.TableSize > 0, "HashTableStructure requires a positive bucket table size.");

        ReadOnlySpan<TKey> keySpan = keys.Span;
        int size = _hashData.TableSize;
        BucketIndex bucketIndex = new BucketIndex(size);

        int[] buckets = new int[size];
        HashTableEntry<TKey>[] entries = new HashTableEntry<TKey>[keySpan.Length];

        for (int i = 0; i < keySpan.Length; i++)
        {
            ulong hashCode = _hashData.HashCodes[i];
            ref int bucket = ref buckets[bucketIndex.Get(hashCode)];

            ref HashTableEntry<TKey> entry = ref entries[i];
            entry.Hash = hashCode;
            entry.Next = bucket - 1;
            entry.Key = keySpan[i];
            bucket = i + 1;
        }

        return new HashTableContext<TKey, TValue>(buckets, entries, !_usesIdentityHash, values);
    }
}