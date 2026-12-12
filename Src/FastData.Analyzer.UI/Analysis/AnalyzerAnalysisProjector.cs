using System.Numerics;
using Genbox.FastData.Library.Analysis;
using Genbox.FastData.Library.Analysis.Abstracts;
using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Library.Analysis.Stats;
using Genbox.FastData.Analyzer.UI.Features.Bits;
using Genbox.FastData.Analyzer.UI.Features.Distribution;
using Genbox.FastData.Analyzer.UI.Features.Recommendations;
using Genbox.FastData.Analyzer.UI.Features.Summary;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using static Genbox.FastData.Analyzer.UI.Presentation.Charts.AnalyzerChartFactory;

namespace Genbox.FastData.Analyzer.UI.Analysis;

internal static class AnalyzerAnalysisProjector
{
    internal static AnalysisResult Project(AnalyzerAnalysisResult result, int segmentSize, SegmentMergeConfig mergeConfig, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();

        return result switch
        {
            IntegerAnalyzerAnalysisResult<sbyte> typed => ProjectInteger(typed, segmentSize, mergeConfig, token),
            IntegerAnalyzerAnalysisResult<byte> typed => ProjectInteger(typed, segmentSize, mergeConfig, token),
            IntegerAnalyzerAnalysisResult<short> typed => ProjectInteger(typed, segmentSize, mergeConfig, token),
            IntegerAnalyzerAnalysisResult<ushort> typed => ProjectInteger(typed, segmentSize, mergeConfig, token),
            IntegerAnalyzerAnalysisResult<int> typed => ProjectInteger(typed, segmentSize, mergeConfig, token),
            IntegerAnalyzerAnalysisResult<uint> typed => ProjectInteger(typed, segmentSize, mergeConfig, token),
            IntegerAnalyzerAnalysisResult<long> typed => ProjectInteger(typed, segmentSize, mergeConfig, token),
            IntegerAnalyzerAnalysisResult<ulong> typed => ProjectInteger(typed, segmentSize, mergeConfig, token),
            FloatingPointAnalyzerAnalysisResult<float> typed => ProjectFloatingPoint(typed, segmentSize, token),
            FloatingPointAnalyzerAnalysisResult<double> typed => ProjectFloatingPoint(typed, segmentSize, token),
            StringAnalyzerAnalysisResult typed => ProjectString(typed, segmentSize),
            _ => throw new ArgumentException($"Unsupported Analyzer result type {result.GetType().Name}.", nameof(result))
        };
    }

    private static AnalysisResult ProjectInteger<T>(IntegerAnalyzerAnalysisResult<T> result, int segmentSize, SegmentMergeConfig mergeConfig, CancellationToken token)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>, IFormattable
    {
        T[] uniqueValues = result.Dataset.UniqueValues;
        IntSegmentReport<T>[] segments = result.Segments;
        IntegerSegmentStateItem[] segmentItems = new IntegerSegmentStateItem[segments.Length];

        for (int i = 0; i < segments.Length; i++)
        {
            IntAnalysisReport<T> analysis = segments[i].Analysis;
            decimal minimum = decimal.CreateTruncating(analysis.Values.Min);
            decimal maximum = decimal.CreateTruncating(analysis.Values.Max);
            segmentItems[i] = new IntegerSegmentStateItem(minimum, maximum);
        }

        return new AnalysisResult
        {
            Source = result,
            Dataset = new AnalysisDataset(result.Dataset.UniqueValues),
            SegmentSize = segmentSize,
            Chart = CreateBaseChart(uniqueValues),
            Summary = SummaryProjector.CreateData(result.Dataset.InputCount, result.OverallAnalysis),
            Evidence = RecommendationEvidence.FromInteger(result.OverallAnalysis),
            CreateDistribution = options => AnalyzerDistributionBuilder.CreateIntegerDisplayData(uniqueValues, options),
            Bits = BitsProjector.CreateData(result.OverallAnalysis, token),
            IntegerSegments = new IntegerSegmentData(segmentItems, Merge)
        };

        (IReadOnlyList<IntMergedSegmentReport>, SegmentSummaryStats) Merge(SegmentMergeConfig config, CancellationToken mergeToken)
        {
            if (config == mergeConfig)
                return (result.MergedSegments, result.SegmentSummary);

            IReadOnlyList<IntMergedSegmentReport> regions = SegmentMerger.Merge(segments, config, mergeToken);
            return (regions, SegmentSummaryAnalyzer.AnalyzeInteger(regions, mergeToken));
        }
    }

    private static AnalysisResult ProjectFloatingPoint<T>(FloatingPointAnalyzerAnalysisResult<T> result, int segmentSize, CancellationToken token)
        where T : struct, IFloatingPointIeee754<T>, IFormattable
    {
        T[] uniqueValues = result.Dataset.UniqueValues;
        FloatSegmentReport<T>[] segments = result.Segments;
        FloatingPointSegmentStateItem[] segmentItems = new FloatingPointSegmentStateItem[segments.Length];

        for (int i = 0; i < segments.Length; i++)
        {
            FloatSegmentReport<T> segment = segments[i];
            segmentItems[i] = new FloatingPointSegmentStateItem(segment.SegmentIndex,
                segment.StartIndex,
                segment.EndIndex,
                double.CreateChecked(segment.Analysis.Values.Min),
                double.CreateChecked(segment.Analysis.Values.Max),
                segment.SelectedModel.Type,
                segment.SelectedModel.RecognitionScore);
        }

        token.ThrowIfCancellationRequested();
        return new AnalysisResult
        {
            Source = result,
            Dataset = new AnalysisDataset(result.Dataset.UniqueValues),
            SegmentSize = segmentSize,
            Chart = CreateFloatingPointChart(uniqueValues),
            Summary = SummaryProjector.CreateData(result.Dataset.InputCount, result.OverallAnalysis),
            Evidence = RecommendationEvidence.FromFloatingPoint(result.OverallAnalysis),
            CreateDistribution = options => AnalyzerDistributionBuilder.CreateFloatingPointUniqueDisplayData(uniqueValues, options),
            FloatingPointSegments = new FloatingPointSegmentData(segmentItems, result.SegmentSummary)
        };
    }

    private static AnalysisResult ProjectString(StringAnalyzerAnalysisResult result, int segmentSize)
    {
        StringAnalysisReport analysis = result.OverallAnalysis;
        ChartData chart = CreateStringLengthChart(analysis.Utf8Bytes);
        SummaryTabData summary = SummaryProjector.CreateData(result.Dataset.InputCount, analysis);
        RecommendationEvidence evidence = RecommendationEvidence.FromString(analysis);
        return new AnalysisResult
        {
            Source = result,
            Dataset = new AnalysisDataset(result.Dataset.UniqueValues),
            SegmentSize = segmentSize,
            Chart = chart,
            Summary = summary,
            Evidence = evidence,
            CreateDistribution = options => AnalyzerDistributionBuilder.CreateStringDisplayData(analysis.Utf8Bytes, options)
        };
    }
}