using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Structures;

internal sealed class ConditionalStructure<TKey, TValue> : IStructure<TKey, TValue, ConditionalContext<TKey, TValue>>
{
    private const int MaximumKeyCount = 4_096;

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        StructureInfo info = new StructureInfo(StructureCapability.Membership | StructureCapability.KeyValueLookup | StructureCapability.Enumeration)
        {
            IsEstimate = true,
            Note = "Keys are embedded in control flow; generated code size is not included."
        };

        if (keys.Length > MaximumKeyCount)
            info.Errors.Add($"Only supported for at most {MaximumKeyCount} keys.");

        return info;
    }

    public ConditionalContext<TKey, TValue> Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values) => new ConditionalContext<TKey, TValue>(keys, values);
}