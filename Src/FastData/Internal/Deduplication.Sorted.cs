using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Genbox.FastData.Internal;

internal static partial class Deduplication
{
    private static void CompactSorted<TKey, TValue>(Span<TKey> keys, Span<TValue> values, out int uniqueCount) where TKey : INumber<TKey>
    {
        TKey current = keys[0];
        uniqueCount = 1;

        for (int i = 1; i < keys.Length; i++)
        {
            TKey key = keys[i];

            if (key == current)
                continue;

            keys[uniqueCount] = key;

            if (values.Length != 0 && uniqueCount != i)
                values[uniqueCount] = values[i];

            current = key;
            uniqueCount++;
        }
    }

    private static void CompactSorted<TKey, TValue>(TKey[] keys, TValue[] values, IEqualityComparer<TKey> equalityComparer, out int uniqueCount)
    {
        TKey current = keys[0];
        uniqueCount = 1;

        for (int i = 1; i < keys.Length; i++)
        {
            TKey key = keys[i];

            if (equalityComparer.Equals(key, current))
                continue;

            keys[uniqueCount] = key;

            if (values.Length != 0 && uniqueCount != i)
                values[uniqueCount] = values[i];

            current = key;
            uniqueCount++;
        }
    }

    private static bool TryCompactSortedInput<TKey, TValue>(TKey[] keys, TValue[] values, out int uniqueCount) where TKey : INumber<TKey>
    {
        // Leave an already-unique prefix untouched. Most unsorted inputs reject here without any writes.
        ref TKey keysRef = ref keys[0];
        TKey previous = keysRef;

        for (int i = 1; i < keys.Length; i++)
        {
            TKey key = Unsafe.Add(ref keysRef, i);

            if (key < previous)
            {
                uniqueCount = 0;
                return false;
            }

            if (key == previous)
                return TryCompactTail(keys, values, i, out uniqueCount);

            previous = key;
        }

        uniqueCount = keys.Length;
        return true;

        static bool TryCompactTail(Span<TKey> keys, Span<TValue> values, int firstDuplicate, out int uniqueCount)
        {
            ref TKey keysRef = ref keys[0];
            ref TValue valuesRef = ref MemoryMarshal.GetReference(values);
            TKey previous = Unsafe.Add(ref keysRef, firstDuplicate);
            uniqueCount = firstDuplicate;

            for (int i = firstDuplicate + 1; i < keys.Length; i++)
            {
                TKey key = Unsafe.Add(ref keysRef, i);

                if (key < previous)
                {
                    uniqueCount = 0;
                    return false;
                }

                if (key == previous)
                    continue;

                Unsafe.Add(ref keysRef, uniqueCount) = key;
                if (values.Length != 0)
                    Unsafe.Add(ref valuesRef, uniqueCount) = Unsafe.Add(ref valuesRef, i);

                previous = key;
                uniqueCount++;
            }

            return true;
        }
    }

    private static void SortFallback<TKey, TValue>(TKey[] keys, TValue[] values, IComparer<TKey> comparer)
    {
        if (values.Length > 0)
            Array.Sort(keys, values, comparer);
        else
            Array.Sort(keys, comparer);
    }
}