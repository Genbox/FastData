using Genbox.FastData.Config;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Structures;

internal sealed class ConditionalStructure<TKey, TValue> : IStructure<TKey, TValue, ConditionalContext<TKey, TValue>>
{
    private const int MaximumKeyCount = 4_096;

    public StructureCapability SupportedCapabilities => StructureCapability.Membership | StructureCapability.KeyValueLookup | StructureCapability.Enumeration;

    public ConditionalContext<TKey, TValue>? Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        // Bound the size of the unrolled lookup and its compilation/JIT memory use.
        if (keys.Length > MaximumKeyCount)
            return null;

        return new ConditionalContext<TKey, TValue>(keys, values);
    }

    public IEnumerable<IEarlyExit> GetMandatoryExits() => [];
}