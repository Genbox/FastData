using System.Numerics;
using System.Runtime.CompilerServices;
using Genbox.FastData.Config;

namespace Genbox.FastData.Internal;

internal static partial class Deduplication
{
    /*
     * The common case this code optimizes for is numeric key sets with a small value span. Sorting is O(n log n) and moves the value array with the keys,
     * while a bounded seen-map pass is O(n + range). The tradeoff is that we must first prove the numeric range is small and dense enough to keep the temporary map
     * bounded, then fall back to sorting for unsupported types, custom comparers, and sparse or wide ranges.
     */

    internal static void DeduplicateStringKeys<TValue>(DataConfig fdCfg, ref ReadOnlyMemory<string> keys, ref ReadOnlyMemory<TValue> values, IEqualityComparer<string> equalityComparer, IComparer<string> sortComparer)
    {
        // Upstream callers validate keys and values before deduplication.

        string[] keyCopy = new string[keys.Length];
        keys.CopyTo(keyCopy);

        TValue[] valCopy = new TValue[values.Length];
        values.CopyTo(valCopy);

        DeduplicateStringKeysInternal(keyCopy, valCopy, equalityComparer, sortComparer, out int uniqueCount);

        if (fdCfg.ThrowOnDuplicates && uniqueCount != keys.Length)
            throw new InvalidOperationException("Duplicate key found.");

        if (ShouldShrink(keyCopy.Length, uniqueCount))
        {
            keyCopy = CopySlice(keyCopy, uniqueCount);

            if (valCopy.Length != 0)
                valCopy = CopySlice(valCopy, uniqueCount);
        }

        keys = keyCopy.AsMemory(0, uniqueCount);
        values = valCopy.Length > 0 ? valCopy.AsMemory(0, uniqueCount) : valCopy;
    }

    internal static void DeduplicateStringKeysInternal<TValue>(string[] keys, TValue[] values, IEqualityComparer<string> equalityComparer, IComparer<string> sortComparer, out int uniqueCount)
    {
        SortFallback(keys, values, sortComparer);
        CompactSorted(keys, values, equalityComparer, out uniqueCount);
    }

    internal static void DeduplicateNumericKeys<TKey, TValue>(DataConfig fdCfg, ref ReadOnlyMemory<TKey> keys, ref ReadOnlyMemory<TValue> values) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        // Upstream callers validate keys and values before deduplication.

        // For finite domains smaller than the input, a duplicate is guaranteed. This lets ThrowOnDuplicates fail without building any temporary maps.
        if (fdCfg.ThrowOnDuplicates && HasPigeonholeDuplicate<TKey>(keys.Length))
            throw new InvalidOperationException("Duplicate key found.");

        TKey[] keyCopy = new TKey[keys.Length];
        keys.CopyTo(keyCopy);

        TValue[] valCopy = new TValue[values.Length];
        values.CopyTo(valCopy);

        DeduplicateNumericKeysInternal(keyCopy, valCopy, out int uniqueCount);

        if (fdCfg.ThrowOnDuplicates && uniqueCount != keys.Length)
            throw new InvalidOperationException("Duplicate key found.");

        if (ShouldShrink(keyCopy.Length, uniqueCount))
        {
            keyCopy = CopySlice(keyCopy, uniqueCount);

            if (valCopy.Length != 0)
                valCopy = CopySlice(valCopy, uniqueCount);
        }

        keys = keyCopy.AsMemory(0, uniqueCount);
        values = valCopy.Length > 0 ? valCopy.AsMemory(0, uniqueCount) : valCopy;
    }

    internal static void DeduplicateNumericKeysInternal<TKey, TValue>(TKey[] keys, TValue[] values, out int uniqueCount) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        // Prefer already-sorted input first: it avoids both Array.Sort and mapped-range setup.
        if (TryCompactSortedInput(keys, values, out uniqueCount))
            return;

        if (NumericType<TKey>.IsInteger)
        {
            if (Unsafe.SizeOf<TKey>() == 1)
            {
                uniqueCount = DeduplicateSmallInteger<TKey, TValue>(keys, values);
                return;
            }

            if (Unsafe.SizeOf<TKey>() >= 4 && ShouldUseBitSet(keys.Length) && TryDeduplicateIntegerBitSet(keys, values, out uniqueCount))
                return;

            if (TryDeduplicateMappedRange(keys, values, out uniqueCount))
                return;
        }

        if (values.Length > 0)
            Array.Sort(keys, values);
        else
            Array.Sort(keys);

        CompactSorted(keys, values, out uniqueCount);
    }
}