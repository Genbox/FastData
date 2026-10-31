using Genbox.FastData.Library.Analysis.Analysis.Modeling;

namespace Genbox.FastData.Library.Analysis.Analysis.Reports;

/// <summary>Describes the analysis of one source segment.</summary>
/// <param name="SegmentIndex">The zero-based segment index.</param>
/// <param name="StartIndex">The inclusive start index in the prepared input.</param>
/// <param name="EndIndex">The exclusive end index of the segment in the prepared input.</param>
/// <param name="GapFromPreviousSegment">The distance from the preceding segment's final value to this segment's first value, or <see langword="null" /> for the first segment. It is kept outside the interior gap statistics.</param>
/// <param name="Analysis">The analysis of the values within this segment.</param>
public sealed record IntSegmentReport<T>(int SegmentIndex, int StartIndex, int EndIndex, ulong? GapFromPreviousSegment, IntAnalysisReport<T> Analysis)
{
    public ModelFit SelectedModel => Analysis.Models.SelectedModel;
}