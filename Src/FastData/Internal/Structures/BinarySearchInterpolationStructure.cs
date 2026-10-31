using System.Numerics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Structures;

internal sealed class BinarySearchInterpolationStructure<TKey, TValue> : IStructure<TKey, TValue, BinarySearchInterpolationContext<TKey, TValue>> where TKey : INumber<TKey>
{
    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys) => new StructureInfo(StructureCapability.Membership | StructureCapability.KeyValueLookup | StructureCapability.Enumeration | StructureCapability.DirectAccess)
    {
        Dimensions = [("keys", keys.Length)],
        KeySlots = keys.Length
    };

    public BinarySearchInterpolationContext<TKey, TValue> Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        ulong minimum = NumericPrediction.Coordinate(keys.Span[0]);
        ulong range = unchecked(NumericPrediction.Coordinate(keys.Span[^1]) - minimum);
        return new BinarySearchInterpolationContext<TKey, TValue>(keys, values, minimum, range);
    }
}