using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Genbox.FastData.Internal;

internal static partial class Deduplication
{
    private static int DeduplicateSmallInteger<TKey, TValue>(Span<TKey> keys, Span<TValue> values) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        if (values.Length == 0)
            return DeduplicateSmallIntegerKeys(keys);

        Span<byte> seen = stackalloc byte[256];
        seen.Clear();

        // Bias signed bytes into sorted index order: -128..127 maps to 0..255.
        TValue[] rentedValueMap = ArrayPool<TValue>.Shared.Rent(256);
        Span<TValue> valueMap = rentedValueMap.AsSpan(0, 256);

        ref TKey keysRef = ref keys[0];
        ref TValue valuesRef = ref values[0];
        ref byte seenRef = ref seen[0];
        ref TValue valueMapRef = ref valueMap[0];

        for (int i = 0; i < keys.Length; i++)
        {
            TKey key = Unsafe.Add(ref keysRef, i);
            int index = IntegerOffset(TKey.MinValue, key);
            ref byte seenValue = ref Unsafe.Add(ref seenRef, index);

            if (seenValue != 0)
                continue;

            seenValue = 1;
            Unsafe.Add(ref valueMapRef, index) = Unsafe.Add(ref valuesRef, i);
        }

        int writeIndex = 0;

        for (int i = 0; i < 256; i++)
        {
            if (Unsafe.Add(ref seenRef, i) == 0)
                continue;

            Unsafe.Add(ref keysRef, writeIndex) = unchecked(TKey.MinValue + TKey.CreateTruncating(i));
            Unsafe.Add(ref valuesRef, writeIndex) = Unsafe.Add(ref valueMapRef, i);
            writeIndex++;
        }

        ArrayPool<TValue>.Shared.Return(rentedValueMap, true);
        return writeIndex;

        static int DeduplicateSmallIntegerKeys(Span<TKey> keys)
        {
            Span<byte> seen = stackalloc byte[256];
            seen.Clear();

            ref TKey keysRef = ref keys[0];
            ref byte seenRef = ref seen[0];

            for (int i = 0; i < keys.Length; i++)
            {
                TKey key = Unsafe.Add(ref keysRef, i);
                int index = IntegerOffset(TKey.MinValue, key);
                Unsafe.Add(ref seenRef, index) = 1;
            }

            int writeIndex = 0;

            for (int i = 0; i < 256; i++)
            {
                if (Unsafe.Add(ref seenRef, i) == 0)
                    continue;

                Unsafe.Add(ref keysRef, writeIndex) = unchecked(TKey.MinValue + TKey.CreateTruncating(i));
                writeIndex++;
            }

            return writeIndex;
        }
    }

    private static bool TryDeduplicateMappedRange<TKey, TValue>(Span<TKey> keys, Span<TValue> values, out int uniqueCount) where TKey : unmanaged, INumber<TKey>
    {
        if (!TryGetIntegerRange(keys, MaxMappedRange, out TKey min, out int range) || !IsMappedRangeUsable(keys.Length, values.Length, range))
        {
            uniqueCount = 0;
            return false;
        }

        Span<byte> seen = stackalloc byte[range];
        seen.Clear();

        if (values.Length == 0)
        {
            uniqueCount = DeduplicateKeys(keys, min, seen);
            return true;
        }

        TValue[] rentedValueMap = ArrayPool<TValue>.Shared.Rent(range);
        Span<TValue> valueMap = rentedValueMap.AsSpan(0, range);
        ref TKey keysRef = ref keys[0];
        ref TValue valuesRef = ref values[0];
        ref byte seenRef = ref seen[0];
        ref TValue valueMapRef = ref valueMap[0];

        for (int i = 0; i < keys.Length; i++)
        {
            int index = IntegerOffset(min, Unsafe.Add(ref keysRef, i));
            ref byte seenValue = ref Unsafe.Add(ref seenRef, index);
            if (seenValue != 0)
                continue;

            seenValue = 1;
            Unsafe.Add(ref valueMapRef, index) = Unsafe.Add(ref valuesRef, i);
        }

        int writeIndex = 0;

        for (int i = 0; i < range; i++)
        {
            if (Unsafe.Add(ref seenRef, i) == 0)
                continue;

            Unsafe.Add(ref keysRef, writeIndex) = unchecked(min + TKey.CreateTruncating(i));
            Unsafe.Add(ref valuesRef, writeIndex) = Unsafe.Add(ref valueMapRef, i);
            writeIndex++;
        }

        ArrayPool<TValue>.Shared.Return(rentedValueMap, true);
        uniqueCount = writeIndex;
        return true;

        static int DeduplicateKeys(Span<TKey> keys, TKey min, Span<byte> seen)
        {
            ref TKey keysRef = ref keys[0];
            ref byte seenRef = ref seen[0];

            for (int i = 0; i < keys.Length; i++)
            {
                int index = IntegerOffset(min, Unsafe.Add(ref keysRef, i));
                Unsafe.Add(ref seenRef, index) = 1;
            }

            int writeIndex = 0;

            for (int i = 0; i < seen.Length; i++)
            {
                if (Unsafe.Add(ref seenRef, i) == 0)
                    continue;

                Unsafe.Add(ref keysRef, writeIndex) = unchecked(min + TKey.CreateTruncating(i));
                writeIndex++;
            }

            return writeIndex;
        }
    }
}