using System.Numerics;
using Genbox.FastData.Library.Analysis.Abstracts;
using Genbox.FastData.Library.Analysis.Data;
using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Orchestration;

public sealed class FloatingPointAnalyzerAnalysisResult<T>(PreparedDataset<T> dataset, FloatAnalysisReport<T> overallAnalysis, FloatSegmentReport<T>[] segments, SegmentSummaryStats segmentSummary) : AnalyzerAnalysisResult<T>(dataset) where T : struct, IFloatingPointIeee754<T>
{
    public FloatAnalysisReport<T> OverallAnalysis { get; } = overallAnalysis;
    public FloatSegmentReport<T>[] Segments { get; } = segments;
    public SegmentSummaryStats SegmentSummary { get; } = segmentSummary;
}