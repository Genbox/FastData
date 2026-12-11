using System.Numerics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Data;

namespace Genbox.FastData.Internal.Structures;

internal sealed class RangeStructure<TKey, TValue>(DataRanges<TKey> ranges) : IStructure<TKey, TValue, RangeContext<TKey>> where TKey : INumber<TKey>
{
    private readonly List<(TKey Start, TKey End)> _ranges = ranges.Ranges;

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys) => new StructureInfo(StructureCapability.Membership | StructureCapability.Enumeration)
    {
        // Floating-point min/max bounds also contain values between the keys.
        Errors = NumericType<TKey>.IsInteger ? [] : ["Only integral keys are supported."],
        Dimensions = [("ranges", _ranges.Count)],
        KeySlots = _ranges.Count == 1 ? 0 : (long)_ranges.Count * 2,
        IsEstimate = true,
        Note = "Upper estimate before range endpoint type reduction; embedded bounds are excluded."
    };

    public RangeContext<TKey> Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values) => new RangeContext<TKey>(_ranges.ToArray());
}