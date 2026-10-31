using System.Numerics;
using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis;

/// <summary>Summarizes model recognition across segments or merged regions.</summary>
/// <remarks>
/// One pass tallies represented values per <see cref="ModelType" /> in a stack-allocated array indexed by the enum value. The model with the
/// most values is dominant; ties go to the model observed first.
/// </remarks>
public static class SegmentSummaryAnalyzer
{
    private const int ModelTypeCount = (int)ModelType.Other + 1;

    public static SegmentSummaryStats AnalyzeInteger(IReadOnlyList<IntMergedSegmentReport> segments, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(segments);
        return Analyze(segments, static segment => new SegmentSummaryItem(segment.ModelType, segment.AverageRecognitionScore, segment.MinimumRecognitionScore, segment.ValueCount), token);
    }

    public static SegmentSummaryStats AnalyzeFloatingPoint<T>(IReadOnlyList<FloatSegmentReport<T>> segments, CancellationToken token = default) where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(segments);
        return Analyze(segments, static segment => new SegmentSummaryItem(segment.SelectedModel.Type, segment.SelectedModel.RecognitionScore, segment.SelectedModel.RecognitionScore, segment.EndIndex - segment.StartIndex), token);
    }

    private static SegmentSummaryStats Analyze<TSegment>(IReadOnlyList<TSegment> segments, Func<TSegment, SegmentSummaryItem> select, CancellationToken token)
    {
        double recognitionScoreSum = 0.0d;
        double minimumRecognitionScore = segments.Count == 0 ? 0.0d : double.MaxValue;
        Span<int> modelValueCounts = stackalloc int[ModelTypeCount];
        Span<ModelType> modelObservationOrder = stackalloc ModelType[ModelTypeCount];
        modelValueCounts.Clear();
        int observedModelCount = 0;

        for (int i = 0; i < segments.Count; i++)
        {
            CancellationHelper.ThrowIfCancellationRequested(i, token);

            SegmentSummaryItem segment = select(segments[i]);
            int modelIndex = (int)segment.ModelType;

            recognitionScoreSum += segment.AverageRecognitionScore;
            minimumRecognitionScore = Math.Min(minimumRecognitionScore, segment.MinimumRecognitionScore);

            if (modelValueCounts[modelIndex] == 0)
                modelObservationOrder[observedModelCount++] = segment.ModelType;

            modelValueCounts[modelIndex] += segment.ValueCount;
        }

        ModelType dominantModel = ModelType.Other;
        int dominantValueCount = 0;

        for (int i = 0; i < observedModelCount; i++)
        {
            ModelType model = modelObservationOrder[i];
            int valueCount = modelValueCounts[(int)model];

            if (valueCount <= dominantValueCount)
                continue;

            dominantModel = model;
            dominantValueCount = valueCount;
        }

        double averageRecognitionScore = segments.Count == 0 ? 0.0d : recognitionScoreSum / segments.Count;
        return new SegmentSummaryStats(segments.Count, averageRecognitionScore, minimumRecognitionScore, dominantModel, dominantValueCount);
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct SegmentSummaryItem(ModelType ModelType, double AverageRecognitionScore, double MinimumRecognitionScore, int ValueCount);
}