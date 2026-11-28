using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Structures;

internal sealed class BinarySearchStructure<TKey, TValue> : IStructure<TKey, TValue, BinarySearchContext<TKey, TValue>>
{
    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys) => new StructureInfo(StructureCapability.Membership | StructureCapability.KeyValueLookup | StructureCapability.Enumeration | StructureCapability.DirectAccess)
    {
        Dimensions = [("keys", keys.Length)],
        KeySlots = keys.Length
    };

    public BinarySearchContext<TKey, TValue> Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values) => new BinarySearchContext<TKey, TValue>(keys, values) { SortedByFrontend = true };
}