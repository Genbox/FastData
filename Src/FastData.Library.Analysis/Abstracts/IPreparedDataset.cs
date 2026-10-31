namespace Genbox.FastData.Library.Analysis.Abstracts;

/// <summary>A prepared dataset whose value type is known only at run time.</summary>
public interface IPreparedDataset
{
    /// <summary>Gets the sorted unique values as an array of the analyzed storage type.</summary>
    Array UniqueValues { get; }

    /// <summary>Gets the number of values before duplicates were removed.</summary>
    int InputCount { get; }

    int UniqueCount { get; }
    int DuplicateCount { get; }
}