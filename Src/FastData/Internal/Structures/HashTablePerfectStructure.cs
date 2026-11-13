using System.Diagnostics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Internal.Structures;

internal sealed class HashTablePerfectStructure<TKey, TValue> : IStructure<TKey, TValue, HashTablePerfectContext<TKey, TValue>>
{
    private readonly HashData _hashData;
    private readonly bool _usesIdentityHash;

    internal HashTablePerfectStructure(HashData hashData, bool usesIdentityHash)
    {
        _hashData = hashData;
        _usesIdentityHash = usesIdentityHash;
    }

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        bool storeHash = !_usesIdentityHash || _hashData.TableSize != keys.Length;
        StructureInfo info = new StructureInfo(StructureCapability.Membership | StructureCapability.KeyValueLookup)
        {
            Dimensions = [("entries", _hashData.TableSize)],
            OverheadBytes = storeHash ? (long)_hashData.TableSize * sizeof(ulong) : 0,
            KeySlots = _hashData.TableSize,
            IsEstimate = storeHash,
            Note = storeHash ? "Upper estimate before hash type reduction." : null
        };

        if (!_hashData.HashCodesPerfect)
            info.Errors.Add("Only supported with a perfect hash function.");

        return info;
    }

    public HashTablePerfectContext<TKey, TValue> Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        Debug.Assert(!keys.IsEmpty, "HashTablePerfectStructure requires at least one key.");
        Debug.Assert(values.IsEmpty || values.Length == keys.Length, "HashTablePerfectStructure requires value count to match key count when values are present.");
        Debug.Assert(_hashData.CapacityFactor > 0, "HashTablePerfectStructure requires a positive capacity factor.");
        Debug.Assert(_hashData.HashCodes.Length >= keys.Length, "HashTablePerfectStructure requires one hash code per key.");
        Debug.Assert(_hashData.TableSize > 0, "HashTablePerfectStructure requires a positive table size.");

        bool hasValues = !values.IsEmpty;
        ReadOnlySpan<TKey> keySpan = keys.Span;
        ReadOnlySpan<TValue> valueSpan = values.Span;
        int size = _hashData.TableSize;
        BucketIndex bucketIndex = new BucketIndex(size);
        bool hasEmptySlots = size != keySpan.Length;
        bool storeHashCode = !_usesIdentityHash || hasEmptySlots;
        ulong[] hashCodes = _hashData.HashCodes;
        KeyValuePair<TKey, ulong>[] pairs = new KeyValuePair<TKey, ulong>[size];
        TValue[]? denseValues = hasValues ? new TValue[size] : null;

        if (hasEmptySlots)
        {
            ulong sentinel = GetSentinel(_hashData, hashCodes, keySpan.Length);

            // Fill with a real key rather than default: the sentinel hash may equal the hash of an absent key
            // (e.g. 0), but a lookup of the real key always lands on its own occupied slot, so no absent key matches.
            KeyValuePair<TKey, ulong> fillEntry = new KeyValuePair<TKey, ulong>(keySpan[0], sentinel);

            for (int i = 0; i < size; i++)
                pairs[i] = fillEntry;
        }

        //We need to reorder the data to match hashes
        for (int i = 0; i < keySpan.Length; i++)
        {
            int index = bucketIndex.Get(hashCodes[i]);
            pairs[index] = new KeyValuePair<TKey, ulong>(keySpan[i], hashCodes[i]);

            if (hasValues)
                denseValues![index] = valueSpan[i];
        }

        return new HashTablePerfectContext<TKey, TValue>(pairs, storeHashCode, denseValues);
    }

    private static ulong GetSentinel(HashData hashData, ulong[] hashCodes, int count)
    {
        Debug.Assert(count > 0, "Sentinel selection requires at least one hash code.");
        Debug.Assert(hashCodes.Length >= count, "Sentinel selection requires hashCodes to contain count entries.");

        if (hashData.MaxHashCode != ulong.MaxValue)
            return hashData.MaxHashCode + 1;

        if (hashData.MinHashCode != 0)
            return hashData.MinHashCode - 1;

        ulong candidate = 1;

        while (true)
        {
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                if (hashCodes[i] == candidate)
                {
                    found = true;
                    break;
                }
            }

            if (!found)
                return candidate;

            candidate++;

            if (candidate == 0)
                throw new InvalidOperationException("Unable to find a sentinel hash value.");
        }
    }
}