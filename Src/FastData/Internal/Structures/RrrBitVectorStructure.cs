using System.Diagnostics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Generators.Extensions;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Structures;

internal sealed class RrrBitVectorStructure<TKey, TValue> : IStructure<TKey, TValue, RrrBitVectorContext>
{
    private const int BlockSize = 15;
    private readonly TKey _maxValue;
    private readonly TKey _minValue;
    private readonly bool _typeReductionEnabled;

    internal RrrBitVectorStructure(TKey minValue, TKey maxValue, bool typeReductionEnabled = true)
    {
        _minValue = minValue;
        _maxValue = maxValue;
        _typeReductionEnabled = typeReductionEnabled;
    }

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        List<string> errors = [];
        (string Name, long Value)[] dimensions = [];
        long overheadBytes = 0;

        if (!Type.GetTypeCode(typeof(TKey)).IsIntegral())
            errors.Add("Only integral keys are supported.");
        else
        {
            (int count, bool sparse, int indexBytes) = GetLayout(keys);
            dimensions = sparse ? [("masks", count), ("blockIndices", count)] : [("masks", count)];
            overheadBytes = ((long)count * sizeof(ushort)) + (sparse ? (long)count * indexBytes : 0);
        }

        return new StructureInfo(StructureCapability.Membership)
        {
            Errors = errors,
            MandatoryExits = [new ValueLessThanEarlyExit<TKey>(_minValue), new ValueGreaterThanEarlyExit<TKey>(_maxValue)],
            Dimensions = dimensions,
            OverheadBytes = overheadBytes
        };
    }

    public RrrBitVectorContext Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        Debug.Assert(!keys.IsEmpty, "RrrBitVectorStructure requires at least one key.");

        (int count, bool sparse, _) = GetLayout(keys);
        ushort[] masks = new ushort[count];
        ulong[] blockIndices = sparse ? new ulong[count] : [];
        ulong min = MapKeyToSortable(_minValue);
        ReadOnlySpan<TKey> span = keys.Span;
        int keyIndex = 0;
        int occupiedIndex = 0;

        // Process occupied blocks only. Dense masks already contain zeros for empty blocks.
        while (keyIndex < span.Length)
        {
            ulong normalized = MapKeyToSortable(span[keyIndex]) - min;
            ulong block = normalized / BlockSize;
            ushort mask = 0;

            do
            {
                mask |= (ushort)(1 << (int)(normalized % BlockSize));
                keyIndex++;
                if (keyIndex == span.Length)
                    break;
                normalized = MapKeyToSortable(span[keyIndex]) - min;
            } while (normalized / BlockSize == block);

            int index = sparse ? occupiedIndex++ : (int)block;
            masks[index] = mask;
            if (sparse)
                blockIndices[index] = block;
        }

        return new RrrBitVectorContext(min, MapKeyToSortable(_maxValue), BlockSize, [], [], blockIndices) { Masks = masks };
    }

    private (int Count, bool Sparse, int IndexBytes) GetLayout(ReadOnlyMemory<TKey> keys)
    {
        ulong min = MapKeyToSortable(_minValue);

        // Divide the inclusive range without computing range + 1, which overflows for the full UInt64 universe.
        ulong blocks = ((MapKeyToSortable(_maxValue) - min) / BlockSize) + 1;
        int occupied = 0;
        ulong previous = ulong.MaxValue;

        foreach (TKey key in keys.Span)
        {
            ulong block = (MapKeyToSortable(key) - min) / BlockSize;

            if (block != previous)
            {
                occupied++;
                previous = block;
            }
        }

        ulong maximumBlock = blocks - 1;
        int indexBytes = sizeof(ulong);

        if (_typeReductionEnabled)
        {
            indexBytes = maximumBlock switch
            {
                <= byte.MaxValue => sizeof(byte),
                <= ushort.MaxValue => sizeof(ushort),
                <= uint.MaxValue => sizeof(uint),
                _ => sizeof(ulong)
            };
        }

        // Raw masks never exceed the byte class plus fixed-width offset payload, even after reduction.
        // Compare directory widths as emitted by generators, and favor direct indexing on ties.
        bool sparse = blocks > int.MaxValue || (ulong)occupied * (ulong)(indexBytes + sizeof(ushort)) < blocks * sizeof(ushort);
        return (sparse ? occupied : (int)blocks, sparse, indexBytes);
    }

    private static ulong MapKeyToSortable(TKey key)
    {
        if (typeof(TKey) == typeof(char))
            return Cast<char>(key);

        if (typeof(TKey) == typeof(byte))
            return Cast<byte>(key);

        if (typeof(TKey) == typeof(ushort))
            return Cast<ushort>(key);

        if (typeof(TKey) == typeof(uint))
            return Cast<uint>(key);

        if (typeof(TKey) == typeof(ulong))
            return Cast<ulong>(key);

        if (typeof(TKey) == typeof(sbyte))
            return unchecked((byte)(Cast<sbyte>(key) ^ sbyte.MinValue));

        if (typeof(TKey) == typeof(short))
            return unchecked((ushort)(Cast<short>(key) ^ short.MinValue));

        if (typeof(TKey) == typeof(int))
            return unchecked((uint)(Cast<int>(key) ^ int.MinValue));

        if (typeof(TKey) == typeof(long))
            return unchecked((ulong)(Cast<long>(key) ^ long.MinValue));

        throw new InvalidOperationException("RRR bitvector only supports integral key types.");
    }

    private static T Cast<T>(TKey key) => (T)(object)key!;
}