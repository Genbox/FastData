using Genbox.FastData.Library.Analysis.Abstracts;

namespace Genbox.FastData.Library.Analysis.Data;

public sealed class PreparedDataset<T> : IPreparedDataset
{
    internal PreparedDataset(T[] uniqueValues, int inputCount)
    {
        UniqueValues = uniqueValues;
        InputCount = inputCount;
    }

    public T[] UniqueValues { get; }
    public int InputCount { get; }
    public int UniqueCount => UniqueValues.Length;
    public int DuplicateCount => InputCount - UniqueCount;

    Array IPreparedDataset.UniqueValues => UniqueValues;
}