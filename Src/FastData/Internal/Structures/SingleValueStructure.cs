using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Structures;

internal sealed class SingleValueStructure<TKey, TValue> : IStructure<TKey, TValue, SingleValueContext<TKey, TValue>>
{
    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        StructureInfo info = new StructureInfo(StructureCapability.Membership | StructureCapability.KeyValueLookup | StructureCapability.Enumeration)
        {
            IsEstimate = true,
            Note = "The key is embedded in generated code."
        };

        if (keys.Length != 1)
            info.Errors.Add("Only supported for exactly one key.");

        return info;
    }

    public SingleValueContext<TKey, TValue> Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values) => new SingleValueContext<TKey, TValue>(keys.Span[0], values);
}