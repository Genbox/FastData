using Genbox.FastData.Library.Analysis.Analysis;
using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Modeling;
using Genbox.FastData.Library.Analysis.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Analysis.Stats;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Library.TestData;
using Genbox.FastData.Library.Analysis.Tests.Misc;

namespace Genbox.FastData.Library.Analysis.Tests;

public class SegmentMergerTests
{
    private static readonly SegmentMergeConfig ZeroMergeWeights = new SegmentMergeConfig
    {
        RecognitionScoreSimilarityWeight = 0.0d,
        FitSimilarityWeight = 0.0d,
        GapSimilarityWeight = 0.0d,
        DensitySimilarityWeight = 0.0d,
        EntropySimilarityWeight = 0.0d,
        BoundarySimilarityWeight = 0.0d
    };

    [Fact]
    public void Merge_DoesNotMergeWeakBoundaryAtHighThresholdAndIgnoresUniformWeightScaling()
    {
        ulong[] values = new ulong[DataGenerator.SegmentSize * 2];
        ulong[] first = DataGenerator.Generate(ModelType.Linear);
        ulong[] second = DataGenerator.Generate(ModelType.Linear);

        first.CopyTo(values, 0);

        for (int i = 0; i < second.Length; i++)
            values[first.Length + i] = second[i] + 100_000UL;

        IntSegmentReport<ulong>[] segments = DataAnalyzer.Analyze(values, new IntAnalyzer<ulong>(), AnalysisTestConfig.DefaultAnalysis, TestContext.Current.CancellationToken);

        SegmentMergeConfig highThresholdConfig = AnalysisTestConfig.DefaultMerge with { MergeThreshold = 0.95d };
        IReadOnlyList<IntMergedSegmentReport> merged = SegmentMerger.Merge(segments, highThresholdConfig, TestContext.Current.CancellationToken);

        Assert.Equal(2, merged.Count);
        AnalysisAssertions.AssertMergedRegion(merged[0], ModelType.Linear, 0, 1);
        AnalysisAssertions.AssertMergedRegion(merged[1], ModelType.Linear, 1, 1);

        SegmentMergeConfig scaledWeightConfig = highThresholdConfig with
        {
            RecognitionScoreSimilarityWeight = AnalysisTestConfig.DefaultMerge.RecognitionScoreSimilarityWeight * 2.0d,
            FitSimilarityWeight = AnalysisTestConfig.DefaultMerge.FitSimilarityWeight * 2.0d,
            GapSimilarityWeight = AnalysisTestConfig.DefaultMerge.GapSimilarityWeight * 2.0d,
            DensitySimilarityWeight = AnalysisTestConfig.DefaultMerge.DensitySimilarityWeight * 2.0d,
            EntropySimilarityWeight = AnalysisTestConfig.DefaultMerge.EntropySimilarityWeight * 2.0d,
            BoundarySimilarityWeight = AnalysisTestConfig.DefaultMerge.BoundarySimilarityWeight * 2.0d
        };

        IReadOnlyList<IntMergedSegmentReport> scaledWeightMerged = SegmentMerger.Merge(segments, scaledWeightConfig, TestContext.Current.CancellationToken);

        Assert.Equal(2, scaledWeightMerged.Count);
    }

    [Theory]
    [InlineData(1000UL, 0.5d, 2)] // A one-sided jump to the next segment's scale breaks continuity.
    [InlineData(100UL, 1.0d, 1)] // A boundary gap between both scales continues a smooth multiplicative change.
    public void Merge_BoundaryContinuityComparesTheBoundaryGapWithBothScales(ulong gapFromPreviousSegment, double threshold, int expectedRegionCount)
    {
        IntSegmentReport<ulong>[] segments =
        [
            CreateSegmentReport(0, meanGap: 10),
            CreateSegmentReport(1, meanGap: 1000, gapFromPreviousSegment: gapFromPreviousSegment)
        ];
        SegmentMergeConfig config = ZeroMergeWeights with { BoundarySimilarityWeight = 1.0d, MergeThreshold = threshold };

        IReadOnlyList<IntMergedSegmentReport> merged = SegmentMerger.Merge(segments, config, TestContext.Current.CancellationToken);

        Assert.Equal(expectedRegionCount, merged.Count);
        Assert.Equal(2, merged.Sum(static region => region.SegmentCount));
    }

    [Fact]
    public void Merge_ErrorOnlySimilarityDiscriminatesModelFits()
    {
        IntSegmentReport<ulong> first = CreateSegmentReport(0, score: 0.9d);
        IntSegmentReport<ulong>[] similar = [first, CreateSegmentReport(1, score: 0.8d)];
        IntSegmentReport<ulong>[] dissimilar = [first, CreateSegmentReport(1, score: 0.2d)];
        SegmentMergeConfig config = ZeroMergeWeights with { FitSimilarityWeight = 1.0d };

        Assert.Single(SegmentMerger.Merge(similar, config, TestContext.Current.CancellationToken));
        Assert.Equal(2, SegmentMerger.Merge(dissimilar, config, TestContext.Current.CancellationToken).Count);
    }

    [Theory]
    [InlineData(1.0d, 0.0d, 0.0d)]
    [InlineData(0.0d, 1.0d, 0.0d)]
    [InlineData(0.0d, 0.0d, 1.0d)]
    public void Merge_EntropyOnlySimilarityUsesEveryEntropyDimension(double normalizedGapEntropy,
                                                                     double normalizedBucketEntropy,
                                                                     double normalizedDeltaBitEntropy)
    {
        IntSegmentReport<ulong> first = CreateSegmentReport(0, valueCount: 3);
        IntSegmentReport<ulong>[] matching = [first, CreateSegmentReport(1, valueCount: 3)];
        IntSegmentReport<ulong>[] differing =
        [
            first,
            CreateSegmentReport(1,
                valueCount: 3,
                normalizedGapEntropy: normalizedGapEntropy,
                normalizedBucketEntropy: normalizedBucketEntropy,
                normalizedDeltaBitEntropy: normalizedDeltaBitEntropy)
        ];
        SegmentMergeConfig config = ZeroMergeWeights with { EntropySimilarityWeight = 1.0d };

        Assert.Single(SegmentMerger.Merge(matching, config, TestContext.Current.CancellationToken));
        Assert.Equal(2, SegmentMerger.Merge(differing, config, TestContext.Current.CancellationToken).Count);
    }

    [Fact]
    public void Merge_UsesSingleLinkSimilarityAcrossMergedSegment()
    {
        IntSegmentReport<ulong>[] segments =
        [
            CreateSegmentReport(0, meanGap: 1),
            CreateSegmentReport(1, meanGap: 2),
            CreateSegmentReport(2, meanGap: 4)
        ];
        SegmentMergeConfig config = ZeroMergeWeights with { GapSimilarityWeight = 1.0d, MergeThreshold = 0.5d };

        IntMergedSegmentReport mergedSegment = Assert.Single(SegmentMerger.Merge(segments, config, TestContext.Current.CancellationToken));
        IntSegmentReport<ulong> adjacentEndpoint = CreateSegmentReport(1, meanGap: 4);
        IReadOnlyList<IntMergedSegmentReport> endpoints = SegmentMerger.Merge([segments[0], adjacentEndpoint], config, TestContext.Current.CancellationToken);

        Assert.Equal(3, mergedSegment.SegmentCount);
        Assert.Equal(2, endpoints.Count);
    }

    [Fact]
    public void Merge_AbsorbsIsolatedOutlierBetweenMergeableNeighbors()
    {
        IntSegmentReport<ulong>[] segments = AnalyzeLinearSegments(3, TestContext.Current.CancellationToken);
        ModelFit outlierFit = CreateFit(ModelType.UniformRandom, 0.99d);

        segments[1] = segments[1] with
        {
            Analysis = ReplaceModels(segments[1].Analysis, CreateModels(0.9d).WithCandidate(outlierFit))
        };

        IReadOnlyList<IntMergedSegmentReport> merged = SegmentMerger.Merge(segments, AnalysisTestConfig.DefaultMerge, TestContext.Current.CancellationToken);

        IntMergedSegmentReport mergedSegment = Assert.Single(merged);
        AnalysisAssertions.AssertMergedRegion(mergedSegment, ModelType.Linear, 0, 3);
    }

    [Fact]
    public void Merge_PreservesIsolatedOutlierWhenAbsorptionIsDisabled()
    {
        IntSegmentReport<ulong>[] segments = AnalyzeLinearSegments(3, TestContext.Current.CancellationToken);
        ModelFit outlierFit = CreateFit(ModelType.UniformRandom, 0.99d);

        segments[1] = segments[1] with
        {
            Analysis = ReplaceModels(segments[1].Analysis, CreateModels(0.1d).WithCandidate(outlierFit))
        };

        IReadOnlyList<IntMergedSegmentReport> merged = SegmentMerger.Merge(segments,
            AnalysisTestConfig.ZeroMergeThreshold with { AbsorbIsolatedSegments = false },
            TestContext.Current.CancellationToken);

        Assert.Equal(3, merged.Count);
        AnalysisAssertions.AssertMergedRegion(merged[0], ModelType.Linear, 0, 1);
        AnalysisAssertions.AssertMergedRegion(merged[1], ModelType.UniformRandom, 1, 1);
        AnalysisAssertions.AssertMergedRegion(merged[2], ModelType.Linear, 2, 1);
    }

    [Fact]
    public void Merge_GreedilyAbsorbsOverlappingIsolatedOutliers()
    {
        IntSegmentReport<ulong>[] segments =
        [
            CreateSegmentReport(0),
            CreateSegmentReport(1, ModelType.UniformRandom),
            CreateSegmentReport(2),
            CreateSegmentReport(3, ModelType.UniformRandom),
            CreateSegmentReport(4)
        ];
        SegmentMergeConfig config = ZeroMergeWeights with { RecognitionScoreSimilarityWeight = 1.0d, MergeThreshold = 0.0d };

        IntMergedSegmentReport mergedSegment = Assert.Single(SegmentMerger.Merge(segments, config, TestContext.Current.CancellationToken));

        Assert.Equal(ModelType.Linear, mergedSegment.ModelType);
        Assert.Equal(5, mergedSegment.SegmentCount);
    }

    [Fact]
    public void Merge_UsesEachSegmentFitForTheMergedModelRecognitionScore()
    {
        IntSegmentReport<ulong>[] segments = AnalyzeLinearSegments(3, TestContext.Current.CancellationToken);
        double[] linearRecognitionScores = [0.9d, 0.2d, 0.7d];

        for (int i = 0; i < segments.Length; i++)
        {
            ModelFitSet models = CreateModels(linearRecognitionScores[i]);

            if (i == 1)
            {
                ModelFit outlierFit = CreateFit(ModelType.UniformRandom, 0.99d);
                models = models.WithCandidate(outlierFit);
            }

            segments[i] = segments[i] with
            {
                Analysis = ReplaceModels(segments[i].Analysis, models)
            };
        }

        IReadOnlyList<IntMergedSegmentReport> merged = SegmentMerger.Merge(segments,
            AnalysisTestConfig.ZeroMergeThreshold,
            TestContext.Current.CancellationToken);

        IntMergedSegmentReport mergedSegment = Assert.Single(merged);
        Assert.Equal(0.6d, mergedSegment.AverageRecognitionScore, 12);
        Assert.Equal(0.2d, mergedSegment.MinimumRecognitionScore, 12);
    }

    [Fact]
    public void Merge_AveragesRecognitionScorePerSegmentWithoutValueWeighting()
    {
        IntSegmentReport<ulong>[] segments =
        [
            CreateSegmentReport(0, recognitionScore: 0.7d, valueCount: 2, startIndex: 0),
            CreateSegmentReport(1, recognitionScore: 0.9d, valueCount: 10, startIndex: 2)
        ];
        SegmentMergeConfig config = ZeroMergeWeights with { RecognitionScoreSimilarityWeight = 1.0d, MergeThreshold = 0.7d };

        IntMergedSegmentReport mergedSegment = Assert.Single(SegmentMerger.Merge(segments, config, TestContext.Current.CancellationToken));

        Assert.Equal(12, mergedSegment.ValueCount);
        Assert.Equal(0.8d, mergedSegment.AverageRecognitionScore, 12);
        Assert.Equal(0.7d, mergedSegment.MinimumRecognitionScore, 12);
    }

    [Fact]
    public void Merge_UnrecognizedRegionsHaveNoRecognitionScore()
    {
        IntSegmentReport<ulong>[] segments = AnalyzeLinearSegments(3, TestContext.Current.CancellationToken);
        double[] strongestRecognitionScores = [0.4d, 0.8d, 0.3d];

        for (int i = 0; i < segments.Length; i++)
        {
            ModelFitSet models = CreateModels(strongestRecognitionScores[i]);
            segments[i] = segments[i] with
            {
                Analysis = ReplaceModels(segments[i].Analysis, models)
            };
        }

        IReadOnlyList<IntMergedSegmentReport> merged = SegmentMerger.Merge(segments,
            AnalysisTestConfig.ZeroMergeThreshold,
            TestContext.Current.CancellationToken);

        IntMergedSegmentReport mergedSegment = Assert.Single(merged);
        Assert.Equal(ModelType.Other, mergedSegment.ModelType);
        Assert.Equal(0.0d, mergedSegment.AverageRecognitionScore, 12);
        Assert.Equal(0.0d, mergedSegment.MinimumRecognitionScore, 12);
    }

    private static IntSegmentReport<ulong>[] AnalyzeLinearSegments(int segmentCount, CancellationToken token) => DataAnalyzer.Analyze(DataGenerator.Generate(ModelType.Linear, DataGenerator.SegmentSize * segmentCount), new IntAnalyzer<ulong>(), AnalysisTestConfig.DefaultAnalysis, token);

    private static IntSegmentReport<ulong> CreateSegmentReport(int segmentIndex,
                                                               ModelType modelType = ModelType.Linear,
                                                               double recognitionScore = 0.9d,
                                                               double score = 0.9d,
                                                               ulong meanGap = 10,
                                                               ulong? gapFromPreviousSegment = null,
                                                               int valueCount = 2,
                                                               int? startIndex = null,
                                                               double normalizedGapEntropy = 0.0d,
                                                               double normalizedBucketEntropy = 0.0d,
                                                               double normalizedDeltaBitEntropy = 0.0d)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(valueCount, 2);
        ArgumentOutOfRangeException.ThrowIfZero(meanGap);

        int gapCount = valueCount - 1;
        ulong range = checked(meanGap * (ulong)gapCount);
        int actualStartIndex = startIndex ?? segmentIndex * valueCount;
        ModelFit selectedFit = new ModelFit(modelType, score, recognitionScore);
        ModelFitSet models = CreateModels(0.1d).WithCandidate(selectedFit);

        bool consecutive = meanGap == 1;
        int rangeCount = consecutive ? 1 : valueCount;
        int rangeSize = consecutive ? valueCount : 1;
        int valuesInMultiValueRanges = consecutive ? valueCount : 0;
        int repeatedGapRunCount = gapCount >= 2 ? 1 : 0;
        int repeatedGapCount = gapCount >= 2 ? gapCount : 0;
        double adjacentMatchRatio = gapCount > 1 ? 1.0d : 0.0d;
        double gapEntropy = normalizedGapEntropy * Math.Log2(gapCount);
        double deltaBitEntropy = normalizedDeltaBitEntropy * 64.0d;
        ulong usedBitMask = 0;

        for (int i = 1; i < valueCount; i++)
            usedBitMask |= checked((ulong)i * meanGap);

        IntRangeStats ranges = new IntRangeStats(rangeSize, rangeSize, rangeSize, 0.0d, rangeCount, 0.0d, valuesInMultiValueRanges);
        IntGapStats gaps = new IntGapStats(meanGap, meanGap, meanGap, meanGap, meanGap, 0.0d, gapCount, new EntropyStats(gapEntropy, normalizedGapEntropy, EntropyEstimationMode.Exact), deltaBitEntropy, ReadOnlyMemory<int>.Empty, repeatedGapRunCount, repeatedGapCount, 0, 0.0d, adjacentMatchRatio);
        IntDistributionStats distribution = new IntDistributionStats(normalizedBucketEntropy, normalizedBucketEntropy, 0.0d, 0.0d);
        IntBitStats bits = new IntBitStats(64, usedBitMask, 0, 0.0d, 0.0d, ReadOnlyMemory<int>.Empty, ReadOnlyMemory<int>.Empty, ReadOnlyMemory<int>.Empty);
        IntAnalysisReport<ulong> analysis = new IntAnalysisReport<ulong>(range,
            new IntValueStats<ulong>(0UL, range, 0.0m, 0.0m, valueCount),
            ranges,
            gaps,
            distribution,
            bits,
            models,
            default,
            new LinearRankModel(valueCount, valueCount - 1, 0.0d, 0.0d, 0), default, default, default);

        return new IntSegmentReport<ulong>(segmentIndex, actualStartIndex, actualStartIndex + valueCount, gapFromPreviousSegment, analysis);
    }

    private static ModelFit CreateFit(ModelType type, double recognitionScore) => new ModelFit(type, recognitionScore, recognitionScore);

    private static IntAnalysisReport<ulong> ReplaceModels(IntAnalysisReport<ulong> analysis, ModelFitSet models) => new IntAnalysisReport<ulong>(analysis.Range, analysis.Values, analysis.Ranges, analysis.Gaps, analysis.Distribution, analysis.Bits, models, analysis.Structure, analysis.RankPrediction, analysis.LinearResiduals, analysis.ExponentialResiduals, analysis.PowerLawResiduals);

    private static ModelFitSet CreateModels(double linearRecognitionScore) => new ModelFitSet(CreateFit(ModelType.Linear, linearRecognitionScore), CreateFit(ModelType.PiecewiseLinear, 0.1d), CreateFit(ModelType.Exponential, 0.1d), CreateFit(ModelType.PowerLaw, 0.1d), CreateFit(ModelType.UniformRandom, 0.1d), CreateFit(ModelType.BitPattern, 0.1d), CreateFit(ModelType.DenseRanges, 0.1d), CreateFit(ModelType.PeriodicGaps, 0.1d));
}