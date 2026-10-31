using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Genbox.FastData.Internal;

internal static partial class Deduplication
{
    private static bool TryDeduplicateIntegerBitSet<TKey, TValue>(Span<TKey> keys, Span<TValue> values, out int uniqueCount) where TKey : unmanaged, INumber<TKey>
    {
        int maxRange = (int)Math.Min(MaxBitSetRange, (ulong)keys.Length * MaxBitSetRangeToKeyCountFactor);

        if (!TryGetIntegerRange(keys, maxRange, out TKey min, out int range))
        {
            uniqueCount = 0;
            return false;
        }

        int seenLength = (range + 63) >> 6;
        ulong[] rentedSeen = ArrayPool<ulong>.Shared.Rent(seenLength);
        Span<ulong> seen = rentedSeen.AsSpan(0, seenLength);
        seen.Clear();

        if (values.Length == 0)
        {
            uniqueCount = DeduplicateKeys(keys, min, seen);
            ArrayPool<ulong>.Shared.Return(rentedSeen);
            return true;
        }

        TValue[] rentedValueMap = ArrayPool<TValue>.Shared.Rent(range);
        Span<TValue> valueMap = rentedValueMap.AsSpan(0, range);

        ref TKey keysRef = ref keys[0];
        ref TValue valuesRef = ref values[0];
        ref ulong seenRef = ref seen[0];
        ref TValue valueMapRef = ref valueMap[0];

        for (int i = 0; i < keys.Length; i++)
        {
            int index = IntegerOffset(min, Unsafe.Add(ref keysRef, i));
            ulong mask = 1UL << (index & 63);
            ref ulong seenWord = ref Unsafe.Add(ref seenRef, index >> 6);

            if ((seenWord & mask) == 0)
            {
                seenWord |= mask;
                Unsafe.Add(ref valueMapRef, index) = Unsafe.Add(ref valuesRef, i);
            }
        }

        int writeIndex = 0;

        for (int wordIndex = 0; wordIndex < seen.Length; wordIndex++)
        {
            ulong word = Unsafe.Add(ref seenRef, wordIndex);

            while (word != 0)
            {
                int bit = BitOperations.TrailingZeroCount(word);
                int keyIndex = (wordIndex << 6) + bit;
                Unsafe.Add(ref keysRef, writeIndex) = unchecked(min + TKey.CreateTruncating(keyIndex));
                Unsafe.Add(ref valuesRef, writeIndex) = Unsafe.Add(ref valueMapRef, keyIndex);
                writeIndex++;
                word &= word - 1;
            }
        }

        ArrayPool<TValue>.Shared.Return(rentedValueMap, true);
        ArrayPool<ulong>.Shared.Return(rentedSeen);
        uniqueCount = writeIndex;
        return true;

        static int DeduplicateKeys(Span<TKey> keys, TKey min, Span<ulong> seen)
        {
            ref TKey keysRef = ref keys[0];
            ref ulong seenRef = ref seen[0];
            int minimum = int.CreateTruncating(min);

            for (int i = 0; i < keys.Length; i++)
            {
                int index = unchecked(int.CreateTruncating(Unsafe.Add(ref keysRef, i)) - minimum);
                Unsafe.Add(ref seenRef, index >> 6) |= 1UL << (index & 63);
            }

            int writeIndex = 0;

            for (int wordIndex = 0; wordIndex < seen.Length; wordIndex++)
            {
                ulong word = Unsafe.Add(ref seenRef, wordIndex);

                while (word != 0)
                {
                    int bit = BitOperations.TrailingZeroCount(word);
                    Unsafe.Add(ref keysRef, writeIndex) = unchecked(min + TKey.CreateTruncating((wordIndex << 6) + bit));
                    writeIndex++;
                    word &= word - 1;
                }
            }

            return writeIndex;
        }
    }
}