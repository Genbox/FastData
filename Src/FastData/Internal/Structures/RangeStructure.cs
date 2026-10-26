using System.Diagnostics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.Extensions;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Data;

namespace Genbox.FastData.Internal.Structures;

internal sealed class RangeStructure<TKey, TValue> : IStructure<TKey, TValue, RangeContext<TKey>>
{
    private readonly List<(TKey Start, TKey End)> _ranges;

    internal RangeStructure(DataRanges<TKey> ranges)
    {
        // Floating-point ranges are not exact membership sets. For example, keys [1.0, 3.0]
        // would produce a min/max range that also accepts 2.0.
        Debug.Assert(Type.GetTypeCode(typeof(TKey)).IsIntegral(), "RangeStructure requires integral keys.");
        _ranges = ranges.Ranges;
    }

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys) => new StructureInfo(StructureCapability.Membership | StructureCapability.Enumeration)
    {
        Dimensions = [("ranges", _ranges.Count)],
        KeySlots = _ranges.Count == 1 ? 0 : (long)_ranges.Count * 2,
        IsEstimate = true,
        Note = "Upper estimate before range endpoint type reduction; embedded bounds are excluded."
    };

    public RangeContext<TKey> Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values) => new RangeContext<TKey>(_ranges.ToArray());
}