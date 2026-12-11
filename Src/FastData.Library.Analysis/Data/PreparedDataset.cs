namespace Genbox.FastData.Library.Analysis.Data;

public sealed class PreparedDataset<T>
{
    internal PreparedDataset(T[] uniqueValues, int inputCount)
    {
        UniqueValues = uniqueValues;
        InputCount = inputCount;
    }

    /// <summary>Gets the sorted unique values.</summary>
    public T[] UniqueValues { get; }

    /// <summary>Gets the number of values before duplicates were removed.</summary>
    public int InputCount { get; }

    public int UniqueCount => UniqueValues.Length;
    public int DuplicateCount => InputCount - UniqueCount;
}