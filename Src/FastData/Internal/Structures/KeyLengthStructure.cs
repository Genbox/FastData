using System.Diagnostics;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Structures;

internal sealed class KeyLengthStructure<TKey, TValue> : IStructure<TKey, TValue, KeyLengthContext<TValue>>
{
    private readonly GeneratorEncoding _encoding;
    private readonly int _maxLength;
    private readonly int _minLength;

    internal KeyLengthStructure(int minLength, int maxLength, GeneratorEncoding encoding)
    {
        _minLength = minLength;
        _maxLength = maxLength;
        _encoding = encoding;
    }

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        long slots = ((long)_maxLength - _minLength) + 1;
        StructureInfo info = new StructureInfo(StructureCapability.Membership | StructureCapability.KeyValueLookup | StructureCapability.Enumeration)
        {
            MandatoryExits = GetMandatoryExits(),
            Dimensions = [("lengths", slots)],
            KeySlots = slots
        };

        if (typeof(TKey) != typeof(string))
            info.Errors.Add("Only string keys are supported.");

        return info;
    }

    public KeyLengthContext<TValue> Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        Debug.Assert(!keys.IsEmpty, "KeyLengthStructure requires at least one key.");
        Debug.Assert(values.IsEmpty || values.Length == keys.Length, "KeyLengthStructure requires value count to match key count when values are present.");
        Debug.Assert(_minLength >= 0, "KeyLengthStructure requires a non-negative minimum length.");
        Debug.Assert(_maxLength >= _minLength, "KeyLengthStructure requires maxLength to be greater than or equal to minLength.");
        Debug.Assert(_encoding != GeneratorEncoding.Unknown, "KeyLengthStructure requires a known string length encoding.");

        int range = (_maxLength - _minLength) + 1; //+1 because we need a place for zero

        string?[] lengths = new string?[range];
        int[] offsets = values.IsEmpty ? [] : new int[range];
        ReadOnlySpan<TKey> keySpan = keys.Span;

        Func<string, int> getLength = StringHelper.GetLengthFunc(_encoding);

        for (int i = 0; i < keySpan.Length; i++)
        {
            string str = (string)(object)keySpan[i]!;
            int idx = getLength(str) - _minLength;
            Debug.Assert((uint)idx < (uint)lengths.Length, "KeyLengthStructure requires every key length to be within the provided min/max range.");
            lengths[idx] = str;

            if (!values.IsEmpty)
                offsets[idx] = i;
        }

        return new KeyLengthContext<TValue>(lengths, _minLength, values, offsets);
    }

    private IEarlyExit[] GetMandatoryExits()
    {
        List<IEarlyExit> exits = new List<IEarlyExit>();
        if (_minLength > 0)
            exits.Add(new LengthLessThanEarlyExit(_minLength));

        if (_maxLength < int.MaxValue)
            exits.Add(new LengthGreaterThanEarlyExit(_maxLength));
        return exits.ToArray();
    }
}