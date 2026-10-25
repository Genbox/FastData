using System.Numerics;
using Genbox.FastData.Analyzer.Abstracts;
using Genbox.FastData.Analyzer.Analysis.Reports;
using Genbox.FastData.Analyzer.Analysis.Stats;
using Genbox.FastData.Analyzer.Data;

namespace Genbox.FastData.Analyzer.Orchestration;

public sealed class FloatingPointAnalyzerAnalysisResult<T>(PreparedDataset<T> dataset, FloatAnalysisReport<T> overallAnalysis, FloatSegmentReport<T>[] segments, SegmentSummaryStats segmentSummary) : AnalyzerAnalysisResult<T>(dataset) where T : struct, IFloatingPointIeee754<T>
{
    public FloatAnalysisReport<T> OverallAnalysis { get; } = overallAnalysis;
    public FloatSegmentReport<T>[] Segments { get; } = segments;
    public SegmentSummaryStats SegmentSummary { get; } = segmentSummary;
}