using System.Numerics;
using Genbox.FastData.Library.Analysis.Abstracts;
using Genbox.FastData.Library.Analysis.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Analysis.Stats;
using Genbox.FastData.Library.Analysis.Data;

namespace Genbox.FastData.Library.Analysis.Orchestration;

public sealed class IntegerAnalyzerAnalysisResult<T>(PreparedDataset<T> dataset, IntAnalysisReport<T> overallAnalysis, IntSegmentReport<T>[] segments, IReadOnlyList<IntMergedSegmentReport> mergedSegments, SegmentSummaryStats segmentSummary) : AnalyzerAnalysisResult<T>(dataset) where T : struct, IBinaryInteger<T>
{
    public IntAnalysisReport<T> OverallAnalysis { get; } = overallAnalysis;
    public IntSegmentReport<T>[] Segments { get; } = segments;

    /// <summary>Gets the regions formed by merging adjacent similar segments, or an empty list when there are no segments.</summary>
    public IReadOnlyList<IntMergedSegmentReport> MergedSegments { get; } = mergedSegments;

    /// <summary>Gets the summary of <see cref="MergedSegments" />.</summary>
    public SegmentSummaryStats SegmentSummary { get; } = segmentSummary;
}