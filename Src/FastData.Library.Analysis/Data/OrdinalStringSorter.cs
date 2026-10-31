using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Data;

/// <summary>Sorts strings in ordinal order by first sorting compact (prefix, index) entries.</summary>
/// <remarks>
/// Sorting a string array directly runs the shared reference-type sort, which calls the comparer through an interface and dereferences two
/// heap objects per comparison. Packing the first eight UTF-16 code units into two integers lets most comparisons finish without touching
/// either string, and the entries sort with fully specialized code. Ties fall back to a full ordinal comparison.
/// </remarks>
internal static class OrdinalStringSorter
{
    // Below this size the entry array and permutation cost more than the comparison sort they replace.
    internal const int MinimumLength = 2048;

    // Code units packed into each 64-bit prefix.
    private const int PrefixLength = 4;

    /// <summary>Sorts <paramref name="values" /> when they are strings ordered by <see cref="StringComparer.Ordinal" /> and the array is large enough.</summary>
    /// <returns><see langword="true" /> when the array was sorted; otherwise <see langword="false" /> and the array is unchanged.</returns>
    public static bool TrySort<T>(T[] values, IComparer<T> comparer)
    {
        if (typeof(T) != typeof(string) || !ReferenceEquals(comparer, StringComparer.Ordinal) || values.Length < MinimumLength)
            return false;

        Sort((string[])(object)values);
        return true;
    }

    private static void Sort(string[] values)
    {
        Entry[] entries = new Entry[values.Length];

        for (int i = 0; i < values.Length; i++)
            entries[i] = new Entry(GetPrefix(values[i], 0), GetPrefix(values[i], PrefixLength), i);

        entries.AsSpan().Sort(new EntryComparer(values));

        string[] original = (string[])values.Clone();

        for (int i = 0; i < entries.Length; i++)
            values[i] = original[entries[i].Index];
    }

    // Big-endian packing keeps integer order equal to ordinal order; positions past the end pad with zero, so a shorter string whose
    // characters all match sorts first or ties, and ties are resolved by the full comparison.
    private static ulong GetPrefix(string value, int start)
    {
        ulong prefix = 0;

        for (int i = start; i < start + PrefixLength; i++)
            prefix = (prefix << 16) | (i < value.Length ? value[i] : 0UL);

        return prefix;
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct Entry(ulong Prefix, ulong Prefix2, int Index);

    [StructLayout(LayoutKind.Auto)]
    private readonly struct EntryComparer(string[] values) : IComparer<Entry>
    {
        public int Compare(Entry x, Entry y)
        {
            if (x.Prefix != y.Prefix)
                return x.Prefix.CompareTo(y.Prefix);

            if (x.Prefix2 != y.Prefix2)
                return x.Prefix2.CompareTo(y.Prefix2);

            return string.CompareOrdinal(values[x.Index], values[y.Index]);
        }
    }
}