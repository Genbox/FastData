using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Structures;

internal sealed class KeyLengthBucketsStructure<TValue>(int minLength, int maxLength, GeneratorEncoding encoding) : IStructure<string, TValue, KeyLengthBucketsContext<string, TValue>>
{
    public StructureInfo GetInfo(ReadOnlyMemory<string> keys)
    {
        long bucketCount = ((long)maxLength - minLength) + 1;
        IEarlyExit[] exits = minLength == 0
            ? [new LengthGreaterThanEarlyExit(maxLength)]
            : [new LengthLessThanEarlyExit(minLength), new LengthGreaterThanEarlyExit(maxLength)];

        StructureInfo info = new StructureInfo(StructureCapability.Membership | StructureCapability.KeyValueLookup | StructureCapability.Enumeration | StructureCapability.DirectAccess)
        {
            MandatoryExits = exits,
            Dimensions = [("lengths", bucketCount), ("entries", keys.Length)],
            KeySlots = keys.Length,
            OverheadBytes = (bucketCount + 1) * sizeof(int),
            IsEstimate = true,
            Note = "Upper estimate before bucket offset type reduction."
        };

        if (bucketCount >= Array.MaxLength)
            info.Errors.Add("The length range is too wide for a bucket table.");

        return info;
    }

    public KeyLengthBucketsContext<string, TValue> Create(ReadOnlyMemory<string> keys, ReadOnlyMemory<TValue> values)
    {
        int bucketCount = (maxLength - minLength) + 1;
        int[] bucketStarts = new int[bucketCount + 1];
        Func<string, int> getLength = StringHelper.GetLengthFunc(encoding);
        ReadOnlySpan<string> keySpan = keys.Span;
        ReadOnlySpan<TValue> valueSpan = values.Span;

        for (int i = 0; i < keySpan.Length; i++)
            bucketStarts[getLength(keySpan[i]) - minLength]++;

        // Each prefix sum gives the exclusive end of its bucket.
        for (int i = 1; i < bucketCount; i++)
            bucketStarts[i] += bucketStarts[i - 1];

        bucketStarts[bucketCount] = keySpan.Length;

        string[] sortedKeys = new string[keySpan.Length];
        TValue[] sortedValues = new TValue[valueSpan.Length];

        // Filling backwards preserves input order within each bucket and leaves its start offset.
        for (int i = keySpan.Length - 1; i >= 0; i--)
        {
            string key = keySpan[i];
            int index = --bucketStarts[getLength(key) - minLength];
            sortedKeys[index] = key;

            if (!valueSpan.IsEmpty)
                sortedValues[index] = valueSpan[i];
        }

        return new KeyLengthBucketsContext<string, TValue>(bucketStarts, minLength, sortedKeys, sortedValues);
    }
}