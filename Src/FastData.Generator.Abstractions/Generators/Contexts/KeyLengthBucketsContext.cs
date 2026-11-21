using Genbox.FastData.Generators.Abstracts;

namespace Genbox.FastData.Generators.Contexts;

/// <summary>Provides keys and optional values grouped into contiguous buckets by key length.</summary>
/// <param name="bucketStarts">Offsets for each length and the terminal key count.</param>
/// <param name="minLength">The shortest key length.</param>
/// <param name="keys">The keys in bucket order.</param>
/// <param name="values">The optional values in the same order as the keys.</param>
public sealed class KeyLengthBucketsContext<TKey, TValue>(int[] bucketStarts, int minLength, TKey[] keys, ReadOnlyMemory<TValue> values) : IContext
{
    /// <summary>Gets the bucket offsets.</summary>
    public int[] BucketStarts { get; } = bucketStarts;

    /// <summary>Gets the shortest key length.</summary>
    public int MinLength { get; } = minLength;

    /// <summary>Gets the keys in bucket order.</summary>
    public TKey[] Keys { get; } = keys;

    /// <summary>Gets the values in bucket order.</summary>
    public ReadOnlyMemory<TValue> Values { get; } = values;

    /// <inheritdoc />
    public long GetOverheadBytes() => BucketStarts.LongLength * sizeof(int);
}