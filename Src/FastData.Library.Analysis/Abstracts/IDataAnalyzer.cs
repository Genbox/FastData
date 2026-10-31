namespace Genbox.FastData.Library.Analysis.Abstracts;

/// <summary>Analyzes one segment of an indexable data set.</summary>
/// <remarks>Implementations must be thread-safe because one instance can analyze multiple segments concurrently.</remarks>
public interface IDataAnalyzer<TValue, out TSegmentReport>
{
    /// <summary>Analyzes one target segment while retaining access to the complete prepared data set.</summary>
    /// <param name="values">The complete prepared data set containing the target segment.</param>
    /// <param name="segmentIndex">The zero-based index assigned to the target segment.</param>
    /// <param name="startIndex">The zero-based source index at which the target segment begins.</param>
    /// <param name="length">The number of values in the target segment.</param>
    /// <param name="token">A token used to cancel target-segment analysis.</param>
    TSegmentReport AnalyzeSegment(ReadOnlyMemory<TValue> values, int segmentIndex, int startIndex, int length, CancellationToken token);
}