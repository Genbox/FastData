using Genbox.FastData.Generators.Abstracts;

namespace Genbox.FastData.Generators.Contexts;

/// <summary>Provides sorted key and value data for binary-search generated structures.</summary>
public sealed class BinarySearchContext<TKey, TValue>(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values) : IContext
{
    internal bool SortedByFrontend { get; init; }

    /// <summary>Gets the keys emitted into the generated structure.</summary>
    public ReadOnlyMemory<TKey> Keys { get; } = keys;

    /// <summary>Gets the values emitted into the generated structure.</summary>
    public ReadOnlyMemory<TValue> Values { get; } = values;

    /// <inheritdoc />
    public long GetOverheadBytes() => 0;
}