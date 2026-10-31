using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Enums;

namespace Genbox.FastData.Library.Analysis.Analysis.Reports;

/// <summary>Describes a contiguous region formed by greedily merging one or more source segments.</summary>
/// <param name="FirstSegmentIndex">The index of the first source segment in the region.</param>
/// <param name="LastSegmentIndex">The index of the last source segment in the region, inclusive.</param>
/// <param name="StartIndex">The inclusive start index of the region in the prepared input.</param>
/// <param name="EndIndex">The exclusive end index of the merged region in the prepared input.</param>
/// <param name="ModelType">The shared model type of the region's mergeable segments. An absorbed isolated segment can have a different selected model.</param>
/// <param name="AverageRecognitionScore">The arithmetic mean of each source segment's recognition score for <paramref name="ModelType" />, without weighting by value count.</param>
/// <param name="MinimumRecognitionScore">The lowest source-segment recognition score for <paramref name="ModelType" /> in the region.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct IntMergedSegmentReport(int FirstSegmentIndex, int LastSegmentIndex, int StartIndex, int EndIndex, ModelType ModelType, double AverageRecognitionScore, double MinimumRecognitionScore)
{
    /// <summary>Gets the number of source segments represented by the region, including absorbed isolated segments.</summary>
    public int SegmentCount => (LastSegmentIndex - FirstSegmentIndex) + 1;

    /// <summary>Gets the total number of prepared input values represented by the region.</summary>
    public int ValueCount => EndIndex - StartIndex;
}