using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;

namespace Genbox.FastData.Library.Analysis.Data;

public static class DatasetPreparer
{
    /// <summary>Sorts the input and compacts its unique values in place.</summary>
    /// <remarks>
    /// This method consumes <paramref name="values" />. The returned unique values alias the input when every value is unique;
    /// otherwise, the compacted prefix is copied to an exact-size array.
    /// <para>
    /// Default numeric ordering uses <see cref="RadixSorter" />, ordinal strings use <see cref="OrdinalStringSorter" />, and every other ordering uses
    /// <see cref="Array.Sort{T}(T[], IComparer{T})" /> (introsort). Duplicates are then removed by one in-place compaction pass over adjacent equal values.
    /// </para>
    /// </remarks>
    public static PreparedDataset<T> Prepare<T>(T[] values, IComparer<T>? comparer = null, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        token.ThrowIfCancellationRequested();
        comparer ??= Comparer<T>.Default;

        // Default numeric ordering can use a linear-time radix sort and ordinal strings a prefix-keyed sort; every other ordering uses the comparer.
        bool sorted;
        if (ReferenceEquals(comparer, Comparer<T>.Default))
            sorted = RadixSorter.TrySort(values, token);
        else
            sorted = OrdinalStringSorter.TrySort(values, comparer);

        if (!sorted)
            Array.Sort(values, comparer);

        token.ThrowIfCancellationRequested();

        if (values.Length == 0)
            return new PreparedDataset<T>(values, 0);

        int uniqueCount = 1;

        for (int source = 1; source < values.Length; source++)
        {
            CancellationHelper.ThrowIfCancellationRequested(source, token);

            if (comparer.Compare(values[source - 1], values[source]) == 0)
                continue;

            if (uniqueCount != source)
                values[uniqueCount] = values[source];

            uniqueCount++;
        }

        if (uniqueCount == values.Length)
            return new PreparedDataset<T>(values, values.Length);

        T[] uniqueValues = GC.AllocateUninitializedArray<T>(uniqueCount);
        Array.Copy(values, uniqueValues, uniqueCount);

        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
            Array.Clear(values, uniqueCount, values.Length - uniqueCount);

        return new PreparedDataset<T>(uniqueValues, values.Length);
    }
}