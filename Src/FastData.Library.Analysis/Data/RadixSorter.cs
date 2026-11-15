using System.Numerics;
using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Helpers;

namespace Genbox.FastData.Library.Analysis.Data;

/// <summary>Sorts integer and floating-point arrays ascending with a least-significant-digit radix sort over bytes.</summary>
/// <remarks>
/// Sorting is the largest preparation cost for large numeric inputs. A radix sort does a fixed number of linear passes instead of
/// O(n log n) comparisons, and skips every byte position on which all keys agree (for example the unused high bytes of small values).
/// Floating-point values are copied into order-preserving unsigned keys, sorted as integers, and mapped back.
/// </remarks>
internal static class RadixSorter
{
    // Below this size the extra buffer and histogram setup cost more than the comparison sort they replace.
    internal const int MinimumLength = 2048;

    private const int BucketCount = 256;

    /// <summary>Sorts <paramref name="values" /> when <typeparamref name="T" /> is a supported numeric type and the array is large enough.</summary>
    /// <returns><see langword="true" /> when the array was sorted; otherwise <see langword="false" /> and the array is unchanged.</returns>
    /// <remarks>Floating-point values must be finite. Negative zero sorts before positive zero; the default comparer treats them as equal.</remarks>
    public static bool TrySort<T>(T[] values, CancellationToken token)
    {
        if (values.Length < MinimumLength)
            return false;

        if (typeof(T) == typeof(sbyte))
            SortIfUnsorted((sbyte[])(object)values, SortIntegers, token);
        else if (typeof(T) == typeof(byte))
            SortIfUnsorted((byte[])(object)values, SortIntegers, token);
        else if (typeof(T) == typeof(short))
            SortIfUnsorted((short[])(object)values, SortIntegers, token);
        else if (typeof(T) == typeof(ushort))
            SortIfUnsorted((ushort[])(object)values, SortIntegers, token);
        else if (typeof(T) == typeof(int))
            SortIfUnsorted((int[])(object)values, SortIntegers, token);
        else if (typeof(T) == typeof(uint))
            SortIfUnsorted((uint[])(object)values, SortIntegers, token);
        else if (typeof(T) == typeof(long))
            SortIfUnsorted((long[])(object)values, SortIntegers, token);
        else if (typeof(T) == typeof(ulong))
            SortIfUnsorted((ulong[])(object)values, SortIntegers, token);
        else if (typeof(T) == typeof(float))
            SortIfUnsorted((float[])(object)values, static (v, t) => SortFloatingPoint(MemoryMarshal.Cast<float, uint>(v.AsSpan()), t), token);
        else if (typeof(T) == typeof(double))
            SortIfUnsorted((double[])(object)values, static (v, t) => SortFloatingPoint(MemoryMarshal.Cast<double, ulong>(v.AsSpan()), t), token);
        else
            return false;

        return true;
    }

    // Already-sorted input is common for key lists, and a radix sort still does every pass on it. One scan, which stops at the first
    // out-of-order pair for unsorted input, skips the sort entirely.
    private static void SortIfUnsorted<T>(T[] values, Action<T[], CancellationToken> sort, CancellationToken token) where T : IComparisonOperators<T, T, bool>
    {
        for (int i = 1; i < values.Length; i++)
        {
            CancellationHelper.ThrowIfCancellationRequested(i, token);

            if (values[i] < values[i - 1])
            {
                sort(values, token);
                return;
            }
        }
    }

    // IEEE 754 bit patterns order like sign-magnitude integers. Flipping every bit of negative values and only the sign bit of
    // positive values gives unsigned keys in numeric order, and the second loop inverts that mapping.
    // The keys use a separate array because the integer sort is fastest on arrays rather than reinterpreted spans.
    private static void SortFloatingPoint<T>(Span<T> bits, CancellationToken token) where T : struct, IBinaryInteger<T>, IMinMaxValue<T>, IUnsignedNumber<T>
    {
        T signBit = (T.MaxValue >> 1) + T.One;
        T[] keys = GC.AllocateUninitializedArray<T>(bits.Length);

        for (int i = 0; i < bits.Length; i++)
            keys[i] = (bits[i] & signBit) != T.Zero ? ~bits[i] : bits[i] | signBit;

        SortIntegers(keys, token);

        for (int i = 0; i < bits.Length; i++)
            bits[i] = (keys[i] & signBit) != T.Zero ? keys[i] & ~signBit : ~keys[i];
    }

    private static void SortIntegers<T>(T[] values, CancellationToken token) where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        int byteCount = T.Zero.GetByteCount();

        // Flipping the sign bit maps signed two's-complement order onto unsigned key order.
        ulong signFlip = T.IsNegative(T.MinValue) ? 1UL << ((byteCount * 8) - 1) : 0UL;
        ulong keyMask = byteCount == 8 ? ulong.MaxValue : (1UL << (byteCount * 8)) - 1UL;

        int[] counts = new int[byteCount * BucketCount];

        for (int i = 0; i < values.Length; i++)
        {
            CancellationHelper.ThrowIfCancellationRequested(i, token);
            ulong key = Key(values[i], signFlip, keyMask);

            for (int offset = 0; offset < counts.Length; offset += BucketCount)
            {
                counts[offset + (int)(key & 0xff)]++;
                key >>= 8;
            }
        }

        T[] source = values;
        T[] destination = GC.AllocateUninitializedArray<T>(values.Length);
        Span<int> positions = stackalloc int[BucketCount];

        for (int pass = 0; pass < byteCount; pass++)
        {
            ReadOnlySpan<int> histogram = counts.AsSpan(pass * BucketCount, BucketCount);

            // A byte on which every key agrees cannot change the order.
            if (histogram.Contains(values.Length))
                continue;

            int position = 0;

            for (int bucket = 0; bucket < BucketCount; bucket++)
            {
                positions[bucket] = position;
                position += histogram[bucket];
            }

            int shift = pass * 8;

            for (int i = 0; i < source.Length; i++)
            {
                CancellationHelper.ThrowIfCancellationRequested(i, token);
                T value = source[i];
                int bucket = (int)((Key(value, signFlip, keyMask) >> shift) & 0xff);
                destination[positions[bucket]++] = value;
            }

            (source, destination) = (destination, source);
        }

        if (!ReferenceEquals(source, values))
            source.AsSpan().CopyTo(values);
    }

    private static ulong Key<T>(T value, ulong signFlip, ulong keyMask) where T : IBinaryInteger<T> => (ulong.CreateTruncating(value) & keyMask) ^ signFlip;
}