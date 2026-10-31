using Genbox.FastData.Generators.Abstracts;

namespace Genbox.FastData.Generators.Contexts;

/// <summary>Provides sorted key and value data for interpolation-search generated structures.</summary>
public sealed class BinarySearchInterpolationContext<TKey, TValue>(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values, ulong minimumCoordinate, ulong coordinateRange) : IContext
{
    /// <summary>Gets the keys emitted into the generated structure.</summary>
    public ReadOnlyMemory<TKey> Keys { get; } = keys;

    /// <summary>Gets the values emitted into the generated structure.</summary>
    public ReadOnlyMemory<TValue> Values { get; } = values;

    /// <summary>Gets the unsigned prediction coordinate of the first key.</summary>
    public ulong MinimumCoordinate { get; } = minimumCoordinate;

    /// <summary>Gets the unsigned distance between the first and last prediction coordinates.</summary>
    public ulong CoordinateRange { get; } = coordinateRange;

    /// <inheritdoc />
    public long GetOverheadBytes() => 0;
}