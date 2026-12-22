using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Presentation;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;
using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Segments;

namespace Genbox.FastData.Analyzer.UI.Features.Segments;

internal sealed record SegmentDisplayData(
    AnalysisResult Analysis,
    IReadOnlyList<IntMergedSegmentReport>? MergedSegments,
    MergedSegmentViewModel[] Rows,
    SummaryStatViewModel[] Cards,
    FeatureError? Error = null)
{
    internal ChartData Chart => Analysis.Chart;

    internal string UnavailableMessage => Rows.Length > 0 ? string.Empty : Error?.Detail ?? $"Segment analysis requires at least {SegmentAnalysisConfig.MinimumSegmentSize.ToInvariant("N0")} unique values; this file has {Analysis.UniqueCount.ToInvariant("N0")} unique values. Overall analysis is available.";
}