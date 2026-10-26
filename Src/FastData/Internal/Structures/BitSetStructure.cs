using System.Diagnostics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Generators.Extensions;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Properties;

namespace Genbox.FastData.Internal.Structures;

internal sealed class BitSetStructure<TKey, TValue> : IStructure<TKey, TValue, BitSetContext<TValue>>
{
    private readonly NumericKeyProperties<TKey> _props;

    internal BitSetStructure(NumericKeyProperties<TKey> props)
    {
        _props = props;
    }

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        long words = (long)(_props.Range / 64) + 1;

        StructureInfo info = new StructureInfo(StructureCapability.Membership | StructureCapability.KeyValueLookup | StructureCapability.Enumeration)
        {
            MandatoryExits = [new ValueLessThanEarlyExit<TKey>(_props.DataRanges.Min), new ValueGreaterThanEarlyExit<TKey>(_props.DataRanges.Max)],
            Dimensions = [("words", words)],
            OverheadBytes = words * sizeof(ulong)
        };

        if (typeof(TKey) == typeof(float) || typeof(TKey) == typeof(double))
            info.Errors.Add("Only integral keys are supported.");

        if (_props.Range > int.MaxValue - 1UL)
            info.Errors.Add($"Only supported for key ranges below {int.MaxValue}.");

        return info;
    }

    public BitSetContext<TValue> Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        Debug.Assert(!keys.IsEmpty, "BitSetStructure requires at least one key.");
        Debug.Assert(values.IsEmpty || values.Length == keys.Length, "BitSetStructure requires value count to match key count when values are present.");

        ReadOnlySpan<TKey> keySpan = keys.Span;
        ReadOnlySpan<TValue> valueSpan = values.Span;

        int range = (int)(_props.Range + 1);
        bool hasOccupancy = values.IsEmpty || !_props.IsConsecutive;
        ulong[] bitset = hasOccupancy ? new ulong[(int)(((long)range + 63) / 64)] : [];
        TValue[]? denseValues = values.IsEmpty ? null : new TValue[range];

        TypeCode typeCode = Type.GetTypeCode(typeof(TKey));

        if (typeCode.IsUnsigned())
        {
            Func<TKey, ulong> conv = typeCode.GetUnsignedValueConverter<TKey>();
            ulong minKey = conv(_props.DataRanges.Min);

            for (int i = 0; i < keySpan.Length; i++)
                SetEntry(conv(keySpan[i]) - minKey, denseValues == null ? default! : valueSpan[i]);
        }
        else
        {
            Func<TKey, long> conv = typeCode.GetSignedValueConverter<TKey>();
            long minKey = conv(_props.DataRanges.Min);

            for (int i = 0; i < keySpan.Length; i++)
                SetEntry((ulong)(conv(keySpan[i]) - minKey), denseValues == null ? default! : valueSpan[i]);
        }

        return new BitSetContext<TValue>(bitset, denseValues, hasOccupancy);

        void SetEntry(ulong offset, TValue value)
        {
            Debug.Assert(offset <= _props.Range, "BitSetStructure requires every key to be within the analyzed numeric range.");

            if (hasOccupancy)
            {
                int word = (int)(offset >> 6);
                bitset[word] |= 1UL << (int)(offset & 63);
            }

            if (denseValues != null)
                denseValues[(int)offset] = value;
        }
    }
}