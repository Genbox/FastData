using System.ComponentModel.DataAnnotations;
using System.Numerics;
using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Modeling;
using Genbox.FastData.Library.Analysis.Analysis.Reports;

namespace Genbox.FastData.Library.Analysis.Segments;

public static class SegmentMerger
{
    /// <summary>Merges adjacent similar segments and summarizes each merged region from its source segment reports.</summary>
    /// <param name="segments">A non-empty collection of ordered, adjacent reports from the same prepared input.</param>
    /// <param name="config">Configuration controlling merge heuristics.</param>
    /// <param name="token">A token used to cancel merging.</param>
    /// <remarks>
    /// Regions are built by single-link clustering along the sequence: one pass compares each adjacent pair and records region starts in a list.
    /// The optional isolated-segment pass compacts that list in place. Similarity is a normalized weighted sum of scale-free ratio and
    /// absolute-difference similarities. The work is linear in the number of segments.
    /// </remarks>
    public static IReadOnlyList<IntMergedSegmentReport> Merge<T>(IReadOnlyList<IntSegmentReport<T>> segments, SegmentMergeConfig? config = null, CancellationToken token = default) where T : struct, IBinaryInteger<T>
    {
        ArgumentNullException.ThrowIfNull(segments);

        if (segments.Count == 0)
            throw new ArgumentException("At least one segment is required.", nameof(segments));

        config ??= new SegmentMergeConfig();
        Validator.ValidateObject(config, new ValidationContext(config), true);

        // Build single-link regions from adjacent pairs.
        List<int> regionStarts = CalculateRegionStarts(segments, config, token);

        if (config.AbsorbIsolatedSegments)
            AbsorbIsolatedSegments(segments, regionStarts, config, token);

        IntMergedSegmentReport[] mergedSegments = new IntMergedSegmentReport[regionStarts.Count];

        for (int regionIndex = 0; regionIndex < regionStarts.Count; regionIndex++)
        {
            CancellationHelper.ThrowIfCancellationRequested(regionIndex, token);
            int start = regionStarts[regionIndex];
            int end = segments.Count;
            if (regionIndex + 1 < regionStarts.Count)
                end = regionStarts[regionIndex + 1];

            int endInclusive = end - 1;
            mergedSegments[regionIndex] = CreateMergedSegment(segments, start, endInclusive, token);
        }

        return mergedSegments;
    }

    private static List<int> CalculateRegionStarts<T>(IReadOnlyList<IntSegmentReport<T>> segments, SegmentMergeConfig config, CancellationToken token) where T : struct, IBinaryInteger<T>
    {
        List<int> regionStarts = [0];
        IntSegmentReport<T> previous = segments[0];

        for (int i = 1; i < segments.Count; i++)
        {
            CancellationHelper.ThrowIfCancellationRequested(i, token);
            IntSegmentReport<T> current = segments[i];

            // Different selected models always create boundaries during the initial pairwise pass. The optional
            // isolated-segment pass may later remove both boundaries around a singleton.
            if (previous.SelectedModel.Type != current.SelectedModel.Type ||
                CalculateSimilarity(previous.Analysis,
                    current.Analysis,
                    config,
                    CalculateBoundaryScore(previous.Analysis.Gaps.Mean, current.Analysis.Gaps.Mean, current.GapFromPreviousSegment)) < config.MergeThreshold)
                regionStarts.Add(i);

            previous = current;
        }

        return regionStarts;
    }

    private static void AbsorbIsolatedSegments<T>(IReadOnlyList<IntSegmentReport<T>> segments, List<int> regionStarts, SegmentMergeConfig config, CancellationToken token) where T : struct, IBinaryInteger<T>
    {
        // Compact boundaries in place while greedily absorbing isolated regions from left to right.
        int writeIndex = 1;
        int cancellationIndex = 0;

        for (int readIndex = 1; readIndex < regionStarts.Count;)
        {
            CancellationHelper.ThrowIfCancellationRequested(cancellationIndex++, token);
            int start = regionStarts[readIndex];

            if (readIndex < regionStarts.Count - 1 && regionStarts[readIndex + 1] - start == 1)
            {
                IntSegmentReport<T> before = segments[start - 1];
                IntSegmentReport<T> isolated = segments[start];
                IntSegmentReport<T> after = segments[start + 1];

                if (before.SelectedModel.Type == after.SelectedModel.Type && CalculateSimilarity(before.Analysis, after.Analysis, config, CalculateIsolatedBoundaryScore(before.Analysis.Gaps.Mean, after.Analysis.Gaps.Mean, isolated.GapFromPreviousSegment, after.GapFromPreviousSegment)) >= config.MergeThreshold)
                {
                    // Dropping both boundaries around the singleton joins the regions on either side. Advancing by
                    // two makes overlapping singleton absorption intentionally greedy from left to right.
                    readIndex += 2;
                    continue;
                }
            }

            regionStarts[writeIndex++] = start;
            readIndex++;
        }

        regionStarts.RemoveRange(writeIndex, regionStarts.Count - writeIndex);
    }

    private static double CalculateSimilarity<T>(IntAnalysisReport<T> left, IntAnalysisReport<T> right, SegmentMergeConfig config, double boundaryScore)
    {
        double mergeWeightTotal = config.SimilarityWeightTotal;

        // Normalize relative weights before multiplication to prevent subnormal underflow, then mix model
        // quality with the gap, density, entropy, and boundary similarities that distinguish model instances.
        ModelFit leftModel = left.Models.SelectedModel;
        ModelFit rightModel = right.Models.SelectedModel;
        double recognitionSimilarity = Math.Min(leftModel.RecognitionScore, rightModel.RecognitionScore);
        double fitScore = 1.0d - Math.Abs(leftModel.Score - rightModel.Score);
        double gapScore = RatioSimilarity(left.Gaps.Mean, right.Gaps.Mean);
        double densityScore = RatioSimilarity(left.Density, right.Density);
        double entropyScore = CalculateEntropySimilarity(left, right);
        return MathHelper.Clamp01((recognitionSimilarity * (config.RecognitionScoreSimilarityWeight / mergeWeightTotal)) + (fitScore * (config.FitSimilarityWeight / mergeWeightTotal)) + (gapScore * (config.GapSimilarityWeight / mergeWeightTotal)) + (densityScore * (config.DensitySimilarityWeight / mergeWeightTotal)) + (entropyScore * (config.EntropySimilarityWeight / mergeWeightTotal)) + (boundaryScore * (config.BoundarySimilarityWeight / mergeWeightTotal)));
    }

    private static IntMergedSegmentReport CreateMergedSegment<T>(IReadOnlyList<IntSegmentReport<T>> segments, int start, int end, CancellationToken token) where T : struct, IBinaryInteger<T>
    {
        IntSegmentReport<T> first = segments[start];
        IntSegmentReport<T> last = segments[end];
        ModelType modelType = first.SelectedModel.Type;
        int segmentCount = (end - start) + 1;

        double recognitionScoreSum = 0.0d;
        double minimumRecognitionScore = double.MaxValue;

        for (int i = start; i <= end; i++)
        {
            CancellationHelper.ThrowIfCancellationRequested(i - start, token);
            IntSegmentReport<T> segment = segments[i];

            // Score every segment against the merged region's model, not against its own selected model. An absorbed outlier
            // can therefore lower the average or minimum recognition score of the resulting region.
            ModelFit selection = segment.Analysis.Models.GetCandidate(modelType);
            recognitionScoreSum += selection.RecognitionScore;
            minimumRecognitionScore = Math.Min(minimumRecognitionScore, selection.RecognitionScore);
        }

        // RecognitionScore is intentionally unweighted so every selection represents one segment.
        double averageScore = recognitionScoreSum / segmentCount;
        return new IntMergedSegmentReport(first.SegmentIndex, last.SegmentIndex, first.StartIndex, last.EndIndex, modelType, averageScore, minimumRecognitionScore);
    }

    private static double CalculateBoundaryScore(double leftMeanGap, double rightMeanGap, ulong? gapFromPreviousSegment)
    {
        if (gapFromPreviousSegment == null)
            return 1.0d;

        // The geometric mean represents a smooth transition between gap scales. An arithmetic mean would be
        // dominated by the larger side and overstate continuity when the scales differ by orders of magnitude.
        double expectedGap = Math.Sqrt(leftMeanGap * rightMeanGap);
        return RatioSimilarity(gapFromPreviousSegment.Value, expectedGap);
    }

    // Score both boundaries around an isolated segment equally so swapping them cannot affect absorption.
    private static double CalculateIsolatedBoundaryScore(double beforeMeanGap, double afterMeanGap, ulong? leftBoundaryGap, ulong? rightBoundaryGap) => (CalculateBoundaryScore(beforeMeanGap, afterMeanGap, leftBoundaryGap) + CalculateBoundaryScore(beforeMeanGap, afterMeanGap, rightBoundaryGap)) * 0.5d;

    // Treat the three normalized entropy dimensions as equally informative.
    private static double CalculateEntropySimilarity<T>(IntAnalysisReport<T> left, IntAnalysisReport<T> right) => (CalculateDifferenceSimilarity(left.Gaps.NormalizedEntropy, right.Gaps.NormalizedEntropy) + CalculateDifferenceSimilarity(left.Distribution.NormalizedEntropy, right.Distribution.NormalizedEntropy) + CalculateDifferenceSimilarity(left.NormalizedDeltaBitEntropy, right.NormalizedDeltaBitEntropy)) / 3.0d;

    private static double CalculateDifferenceSimilarity(double left, double right) => 1.0d - Math.Abs(left - right);

    private static double RatioSimilarity(double left, double right)
    {
        // Use a scale-free ratio and special-case only two exact zeros. An absolute epsilon would make
        // distinct sparse densities appear identical merely because both happen to be small.
        double max = Math.Max(Math.Abs(left), Math.Abs(right));

        if (max == 0.0d)
            return 1.0d;

        return Math.Min(Math.Abs(left), Math.Abs(right)) / max;
    }
}