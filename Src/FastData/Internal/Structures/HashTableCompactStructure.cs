using System.Diagnostics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.Contexts.Misc;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Internal.Structures;

internal sealed class HashTableCompactStructure<TKey, TValue> : IStructure<TKey, TValue, HashTableCompactContext<TKey, TValue>>
{
    private readonly HashData _hashData;
    private readonly bool _usesIdentityHash;

    internal HashTableCompactStructure(HashData hashData, bool usesIdentityHash)
    {
        _hashData = hashData;
        _usesIdentityHash = usesIdentityHash;
    }

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        long buckets = (long)_hashData.TableSize + 1;
        int hashSize = _usesIdentityHash ? 0 : sizeof(ulong);
        return new StructureInfo(StructureCapability.Membership | StructureCapability.KeyValueLookup | StructureCapability.Enumeration)
        {
            Dimensions = [("buckets", buckets), ("entries", keys.Length)],
            OverheadBytes = (buckets * sizeof(int)) + ((long)keys.Length * hashSize),
            KeySlots = keys.Length,
            IsEstimate = true,
            Note = "Upper estimate before index and hash type reduction."
        };
    }

    public HashTableCompactContext<TKey, TValue> Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        Debug.Assert(!keys.IsEmpty, "HashTableCompactStructure requires at least one key.");
        Debug.Assert(values.IsEmpty || values.Length == keys.Length, "HashTableCompactStructure requires value count to match key count when values are present.");
        Debug.Assert(_hashData.CapacityFactor > 0, "HashTableCompactStructure requires a positive capacity factor.");
        Debug.Assert(_hashData.HashCodes.Length >= keys.Length, "HashTableCompactStructure requires one hash code per key.");
        Debug.Assert(_hashData.TableSize > 0, "HashTableCompactStructure requires a positive bucket table size.");

        bool hasValues = !values.IsEmpty;
        ReadOnlySpan<TKey> keySpan = keys.Span;
        ReadOnlySpan<TValue> valueSpan = values.Span;
        int size = _hashData.TableSize;
        BucketIndex bucketIndex = new BucketIndex(size);

        int[] bucketCounts = new int[size];

        for (int i = 0; i < keySpan.Length; i++)
        {
            ulong hashCode = _hashData.HashCodes[i];
            bucketCounts[bucketIndex.Get(hashCode)]++;
        }

        int[] bucketStarts = new int[size + 1];
        int position = 0;

        for (int i = 0; i < bucketCounts.Length; i++)
        {
            bucketStarts[i] = position;
            position += bucketCounts[i];
        }

        bucketStarts[bucketStarts.Length - 1] = position;

        HashTableCompactEntry<TKey>[] entries = new HashTableCompactEntry<TKey>[keySpan.Length];
        TValue[]? denseValues = hasValues ? new TValue[keySpan.Length] : null;
        int[] bucketOffsets = new int[size];

        for (int i = 0; i < keySpan.Length; i++)
        {
            ulong hashCode = _hashData.HashCodes[i];
            int bucket = bucketIndex.Get(hashCode);
            int index = bucketStarts[bucket] + bucketOffsets[bucket]++;

            entries[index] = new HashTableCompactEntry<TKey>(hashCode, keySpan[i]);

            if (hasValues)
                denseValues![index] = valueSpan[i];
        }

        return new HashTableCompactContext<TKey, TValue>(bucketStarts, entries, !_usesIdentityHash, denseValues);
    }
}