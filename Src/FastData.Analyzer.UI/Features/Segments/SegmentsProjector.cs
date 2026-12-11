using System.Globalization;
using System.Numerics;
using Genbox.FastData.Library.Analysis;
using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Stats;
using Genbox.FastData.Library.Analysis.Metadata;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Presentation;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;
using static Genbox.FastData.Analyzer.UI.Presentation.Charts.AnalyzerChartFactory;

namespace Genbox.FastData.Analyzer.UI.Features.Segments;

internal static class SegmentsProjector
{
    internal static SegmentDisplayData PrepareInteger(AnalysisResult analysis, SegmentMergeConfig config, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        IntegerSegmentData state = analysis.IntegerSegments!;
        if (state.Segments.Count == 0)
            return new SegmentDisplayData(analysis, null, [], []);

        try
        {
            IReadOnlyList<IntMergedSegmentReport> merged = state.Merge(config, token);
            SegmentSummaryStats summary = SegmentSummaryAnalyzer.AnalyzeInteger(merged, token);
            MergedSegmentViewModel[] rows = new MergedSegmentViewModel[merged.Count];

            for (int i = 0; i < merged.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                IntMergedSegmentReport segment = merged[i];
                IntegerSegmentStateItem first = state.Segments[segment.FirstSegmentIndex];
                IntegerSegmentStateItem last = state.Segments[segment.LastSegmentIndex];
                (string values, string? exactValues) = AnalyzerNumberFormat.FormatCompactRange((double)first.MinimumValue, first.MinimumValue.ToInvariant("N0"),
                    (double)last.MaximumValue, last.MaximumValue.ToInvariant("N0"));
                rows[i] = new MergedSegmentViewModel(i,
                    $"{segment.FirstSegmentIndex} - {segment.LastSegmentIndex}",
                    $"{segment.StartIndex} - {segment.EndIndex - 1}",
                    values,
                    FormatModelType(segment.ModelType), GetModelBackground(segment.ModelType),
                    segment.SegmentCount, segment.ValueCount,
                    segment.AverageRecognitionScore, segment.MinimumRecognitionScore,
                    exactValues);
            }

            SummaryStatViewModel[] cards = CreateSummaryCards(state.Segments.Count, summary, true);
            return new SegmentDisplayData(analysis, merged, rows, cards);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return new SegmentDisplayData(analysis, null, [], [], new FeatureError("Merge failed", ex.Message));
        }
    }

    internal static SegmentDisplayData PrepareFloatingPoint(AnalysisResult analysis, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        FloatingPointSegmentData state = analysis.FloatingPointSegments!;
        if (state.Segments.Count == 0)
            return new SegmentDisplayData(analysis, null, [], []);

        MergedSegmentViewModel[] rows = new MergedSegmentViewModel[state.Segments.Count];

        for (int i = 0; i < rows.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            FloatingPointSegmentStateItem segment = state.Segments[i];
            (string Display, string ToolTip) range;
            if (analysis.ValueCategory == AnalyzerValueCategory.Float32)
                range = FormatRange((float)segment.MinimumValue, (float)segment.MaximumValue);
            else
                range = FormatRange(segment.MinimumValue, segment.MaximumValue);

            rows[i] = new MergedSegmentViewModel(segment.SegmentIndex,
                segment.SegmentIndex.ToString(CultureInfo.InvariantCulture),
                $"{segment.StartIndex} - {segment.EndIndex - 1}", range.Display,
                FormatModelType(segment.ModelType), GetModelBackground(segment.ModelType), 1,
                segment.EndIndex - segment.StartIndex,
                segment.Confidence, segment.Confidence, range.ToolTip);
        }

        SummaryStatViewModel[] cards = CreateSummaryCards(state.Segments.Count, state.SegmentSummary, false);
        return new SegmentDisplayData(analysis, null, rows, cards);
    }

    private static SummaryStatViewModel[] CreateSummaryCards(int segmentCount, SegmentSummaryStats summary, bool merged) =>
    [
        new SummaryStatViewModel("Segments", segmentCount.ToInvariant("N0"), Detail: merged ? "Before merge" : "Displayed without merging"),
        new SummaryStatViewModel(merged ? "Merged segments" : "Regions", summary.RegionCount.ToInvariant("N0"), Detail: merged ? "Shown in chart and table" : "One per segment"),
        new SummaryStatViewModel("Average confidence", summary.AverageRecognitionScore.ToInvariant("P1"), Detail: merged ? "Across merged segments" : "Across segments"),
        new SummaryStatViewModel("Lowest confidence", summary.MinimumRecognitionScore.ToInvariant("P1"), Detail: merged ? "Weakest merged segment" : "Weakest segment"),
        new SummaryStatViewModel("Dominant model", FormatModelType(summary.DominantModel), Detail: summary.DominantModelValueCount.ToInvariant("N0") + " values")
    ];

    private static (string Display, string ToolTip) FormatRange<T>(T minimum, T maximum) where T : IFloatingPointIeee754<T>, IFormattable
    {
        (string min, string max) = AnalyzerNumberFormat.FormatFloatingPointRange(minimum, maximum);
        return ($"{min} - {max}", $"{AnalyzerNumberFormat.FormatFloatingPointExact(minimum)} - {AnalyzerNumberFormat.FormatFloatingPointExact(maximum)}");
    }
}