using System.Numerics;
using System.Runtime.CompilerServices;

namespace Genbox.FastData.Internal;

internal static partial class Deduplication
{
    private const int MaxMappedRange = 65536;
    private const int MaxMappedRangeWithValues = 16 * 1024;
    private const int MaxMappedRangeToKeyCountFactor = 16;
    private const int MaxBitSetRange = 64 * 1024 * 1024;
    private const int MaxBitSetRangeToKeyCountFactor = 64;
    private const int MappedRangeProbeSampleCount = 64;
    private const int ShrinkThresholdDivisor = 2;

    private static bool ShouldShrink(int length, int uniqueCount) => uniqueCount <= length / ShrinkThresholdDivisor;

    private static bool IsMappedRangeUsable(int keyCount, int valueCount, int range)
    {
        if (valueCount != 0 && range > MaxMappedRangeWithValues)
            return false;

        return range <= (long)keyCount * MaxMappedRangeToKeyCountFactor;
    }

    private static bool ShouldUseBitSet(int keyCount) => (ulong)keyCount * MaxBitSetRangeToKeyCountFactor > MaxMappedRange;

    private static T[] CopySlice<T>(ReadOnlySpan<T> data, int length)
    {
        T[] copy = new T[length];
        data.Slice(0, length).CopyTo(copy);
        return copy;
    }

    private static bool HasPigeonholeDuplicate<TKey>(int keyCount) where TKey : unmanaged => Unsafe.SizeOf<TKey>() <= 2 && keyCount > 1 << (Unsafe.SizeOf<TKey>() * 8);

    // Spread samples from the first to the last item so clustered prefixes do not hide a wide range later in the input.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetSampleIndex(int sampleIndex, int sampleCount, int lastIndex) => (int)(((long)sampleIndex * lastIndex) / (sampleCount - 1));

    // Widen before subtracting: even the distance between long.MinValue and long.MaxValue fits ulong.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong IntegerDistance<TKey>(TKey min, TKey max) where TKey : INumber<TKey> => unchecked(ulong.CreateTruncating(max) - ulong.CreateTruncating(min));

    // Range validation bounds every offset below int.MaxValue, so subtraction of the low 32 bits is exact modulo 2^32.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int IntegerOffset<TKey>(TKey min, TKey value) where TKey : INumber<TKey> => unchecked(int.CreateTruncating(value) - int.CreateTruncating(min));

    private static bool TryGetIntegerRange<TKey>(ReadOnlySpan<TKey> keys, int maxRange, out TKey min, out int range) where TKey : unmanaged, INumber<TKey>
    {
        min = keys[0];
        TKey max = keys[0];
        int sampleCount = Math.Min(keys.Length, MappedRangeProbeSampleCount);

        // Reject sparse input before paying for the full vectorized min/max scan.
        for (int i = 1; i < sampleCount; i++)
        {
            TKey key = keys[GetSampleIndex(i, sampleCount, keys.Length - 1)];
            min = TKey.Min(min, key);
            max = TKey.Max(max, key);

            if (IntegerDistance(min, max) >= (ulong)maxRange)
            {
                range = 0;
                return false;
            }
        }

        if (sampleCount != keys.Length)
            ValueHelper.GetIntegerMinMax(keys, out min, out max);

        ulong distance = IntegerDistance(min, max);

        // Check the distance before adding one so the full 64-bit domain cannot overflow.
        if (distance >= (ulong)maxRange)
        {
            range = 0;
            return false;
        }

        range = (int)distance + 1;
        return true;
    }
}