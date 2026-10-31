using Genbox.FastData.Library.Analysis.Analysis.Modeling;

namespace Genbox.FastData.Library.Analysis.Analysis.Reports;

/// <summary>Describes one fixed-size segment of a prepared floating-point input.</summary>
/// <param name="SegmentIndex">The zero-based segment index.</param>
/// <param name="StartIndex">The inclusive start index in the prepared input.</param>
/// <param name="EndIndex">The exclusive end index of the segment in the prepared input.</param>
/// <param name="NormalizedGapFromPreviousSegment">The boundary gap in coordinates normalized over the complete input range.</param>
/// <param name="Analysis">The analysis of the values within this segment.</param>
public sealed record FloatSegmentReport<T>(int SegmentIndex, int StartIndex, int EndIndex, double? NormalizedGapFromPreviousSegment, FloatAnalysisReport<T> Analysis)
{
    public ModelFit SelectedModel => Analysis.Models.SelectedModel;
}