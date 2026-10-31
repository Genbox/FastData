using Genbox.FastData.Library.Analysis.Analysis;
using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Modeling;
using Genbox.FastData.Library.Analysis.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Analysis.Stats;
using Genbox.FastData.Library.TestData;
using Genbox.FastData.Library.Analysis.Tests.Misc;

namespace Genbox.FastData.Library.Analysis.Tests;

public class IntAnalyzerAnalysisTests
{
    public static TheoryData<ModelType, ulong[]> StatisticalModelCases
    {
        get
        {
            TheoryData<ModelType, ulong[]> cases = new TheoryData<ModelType, ulong[]>();

            foreach (ModelType modelType in DataGenerator.AllModelTypes)
                cases.Add(modelType, DataGenerator.Generate(modelType));

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(StatisticalModelCases))]
    public void Analyze_RecognizesStatisticalModelAndAppliesSampleRecognitionScore(ModelType expectedModelType, ulong[] values)
    {
        IntAnalysisReport<ulong> report = Analyze(values);

        Assert.Equal([ModelType.Linear, ModelType.PiecewiseLinear, ModelType.Exponential, ModelType.PowerLaw, ModelType.UniformRandom, ModelType.BitPattern, ModelType.DenseRanges, ModelType.PeriodicGaps],
            report.Models.Candidates.ToArray().Select(static candidate => candidate.Type));
        Assert.Equal(expectedModelType, report.Models.SelectedModel.Type);
        Assert.True(report.Models.SelectedModel.RecognitionScore >= AnalysisAssertions.MinimumExpectedRecognitionScore);

        ModelFit fit = report.Models.GetCandidate(expectedModelType);

        double score = fit.Score;
        Assert.True(score > 0.0d);
        Assert.Equal((score * report.Values.Count) / (report.Values.Count + 2.0d), fit.RecognitionScore, 12);
    }

    [Fact]
    public void Analyze_ComputesExactStatistics()
    {
        const double tolerance = 1e-12d;
        byte[] values = [0, 3, 4, 7, 8, 11, 12, 15, 16, 19, 20, 23, 24, 27, 28, 31];
        double gapEntropy = Math.Log2(15.0d) - (((8.0d * Math.Log2(8.0d)) + (7.0d * Math.Log2(7.0d))) / 15.0d);
        double rangeEntropy = Math.Log2(9.0d) - (((7.0d * Math.Log2(7.0d)) + (2.0d * Math.Log2(2.0d))) / 9.0d);
        IntAnalysisReport<byte> report = IntAnalyzer<byte>.Analyze(values, TestContext.Current.CancellationToken);
        Assert.Equal(31UL, report.Range);
        Assert.Equal((byte)0, report.Values.Min);
        Assert.Equal((byte)31, report.Values.Max);
        Assert.Equal(values.Length, report.Values.Count);
        Assert.Equal(0.5d, report.Density, tolerance);
        Assert.Equal(0.875d, report.MultiValueRangeRatio, tolerance);

        Assert.Equal(1, report.Ranges.Min);
        Assert.Equal(2, report.Ranges.Max);
        Assert.Equal(16.0d / 9.0d, report.Ranges.Mean, tolerance);
        Assert.Equal(9, report.Ranges.Count);
        Assert.Equal(rangeEntropy, report.Ranges.Entropy, tolerance);
        Assert.Equal(14, report.Ranges.ValuesInMultiValueRanges);
        Assert.Equal(14.0d / 81.0d, report.Ranges.Variance, tolerance);

        Assert.Equal(1UL, report.Gaps.Min);
        Assert.Equal(3UL, report.Gaps.Max);
        Assert.Equal(3UL, report.Gaps.First);
        Assert.Equal(3UL, report.Gaps.Last);
        Assert.Equal(31.0d / 15.0d, report.Gaps.Mean, tolerance);
        Assert.Equal(15, report.Gaps.Count);
        Assert.Equal(gapEntropy, report.Gaps.Entropy, tolerance);
        Assert.Equal(EntropyEstimationMode.Exact, report.Gaps.EntropyStats.Mode);
        Assert.Equal(gapEntropy, report.Gaps.DeltaBitEntropy, tolerance);
        Assert.Equal(0, report.Gaps.RepeatedGapRunCount);
        Assert.Equal(0, report.Gaps.RepeatedGapCount);
        Assert.Equal(2, report.Gaps.DominantCycleLength);
        Assert.Equal(1.0d, report.Gaps.CycleMatchRatio, tolerance);
        Assert.Equal(0.0d, report.Gaps.AdjacentMatchRatio, tolerance);
        Assert.Equal(224.0d / 225.0d, report.Gaps.Variance, tolerance);
        Assert.Equal(15, report.Gaps.DeltaBitCounts.Span[0]);
        Assert.Equal(8, report.Gaps.DeltaBitCounts.Span[1]);

        Assert.Equal(8, report.Bits.BitWidth);
        Assert.Equal(0x1fUL, report.Bits.UsedBitMask);
        Assert.Equal(0UL, report.Bits.AlwaysSetBitMask);
        Assert.Equal(4.0d, report.Bits.LowBitsEntropy, tolerance);
        Assert.Equal(0, report.Bits.TrailingZeroAlignment);
        Assert.Equal(1.0d, report.Bits.NormalizedLowBitsEntropy, tolerance);
        Assert.Equal([8, 8, 8, 8, 8, 0, 0, 0], report.Bits.SetBitCounts.ToArray());
        Assert.Equal([1, 3, 4, 4, 3, 1, 0, 0, 0], report.Bits.PopCountCounts.ToArray());

        Assert.Equal(4.0d, report.Distribution.Entropy, tolerance);
        Assert.Equal(1.0d, report.Distribution.NormalizedEntropy, tolerance);

        Assert.Equal(gapEntropy / 8.0d, report.NormalizedDeltaBitEntropy, tolerance);

        ModelFit periodicGaps = report.Models.GetCandidate(ModelType.PeriodicGaps);
        Assert.Equal(ModelType.PeriodicGaps, periodicGaps.Type);
        Assert.Equal(8.0d / 9.0d, periodicGaps.RecognitionScore, tolerance);
        Assert.Equal(1.0d, periodicGaps.Score, tolerance);
        Assert.Equal(new ModelFit(periodicGaps.Type, periodicGaps.Score, periodicGaps.RecognitionScore), report.Models.SelectedModel);
    }

    [Fact]
    public void AnalyzeSegment_SetsGapFromPreviousSegment()
    {
        ulong[] values = [0UL, 3UL, 6UL, 9UL];
        IntAnalyzer<ulong> analyzer = new IntAnalyzer<ulong>();

        IntSegmentReport<ulong> first = analyzer.AnalyzeSegment(values, 0, 0, 2, TestContext.Current.CancellationToken);
        IntSegmentReport<ulong> second = analyzer.AnalyzeSegment(values, 1, 2, 2, TestContext.Current.CancellationToken);

        Assert.Null(first.GapFromPreviousSegment);
        Assert.Equal(3UL, second.GapFromPreviousSegment);
    }

    [Fact]
    public void Report_ExposesRequiredWidthsAndPerBitEntropies()
    {
        int[] values = [10, 11, 14, 15];

        IntAnalysisReport<int> report = new IntAnalyzer<int>().AnalyzeSegment(values, 0, 0, values.Length, TestContext.Current.CancellationToken).Analysis;

        Assert.Equal(3, report.RequiredOffsetBitWidth);
        Assert.Equal(2, report.RequiredIndexBitWidth);
        Assert.Equal(1.0d, report.GetValueBitEntropy(0), 12);
        Assert.Equal(0.0d, report.GetValueBitEntropy(3), 12);
    }

    [Fact]
    public void Report_ExposesDeltaBitEntropyForEachPosition()
    {
        int[] values = [0, 1, 3, 6];

        IntAnalysisReport<int> report = new IntAnalyzer<int>().AnalyzeSegment(values, 0, 0, values.Length, TestContext.Current.CancellationToken).Analysis;
        double expected = MathHelper.CalculateBinaryEntropy(2, 3);

        Assert.Equal(expected, report.GetDeltaBitEntropy(0), 12);
        Assert.Equal(expected, report.GetDeltaBitEntropy(1), 12);
        Assert.Equal(0.0d, report.GetDeltaBitEntropy(2), 12);
    }

    [Fact]
    public void AnalyzeInteger_MeasuresRankPredictionAndCorrectionWindow()
    {
        int[] values = [0, 1, 4, 9, 16];
        LinearRankModel model = IntAnalyzer<int>.Analyze(values, TestContext.Current.CancellationToken).RankPrediction;
        int[] predictions = values.Select(value => model.PredictIndex(value / 16.0d)).ToArray();

        Assert.Equal([1, 1, 2, 3, 4], predictions);
        Assert.Equal(0.2d, model.MeanAbsoluteError, 12);
        Assert.Equal(1, model.MaximumAbsoluteError);
    }

    [Theory]
    [InlineData(new[] { 10, 11, 12, 13, 14 }, 5UL, 8UL, 6UL)]
    [InlineData(new[] { 10, 11, 12, 30, 31 }, 7UL, 16UL, 8UL)]
    public void AnalyzeInteger_ComparesExplicitStorageLayouts(int[] values, ulong bitmapBytes, ulong rangeTableBytes, ulong packedOffsetBytes)
    {
        IntStorageEstimates storage = IntAnalyzer<int>.Analyze(values, TestContext.Current.CancellationToken).Storage;

        Assert.Equal(20UL, storage.RawKeysBytes);
        Assert.Equal(bitmapBytes, storage.BitmapBytes);
        Assert.Equal(rangeTableBytes, storage.RangeTableBytes);
        Assert.Equal(packedOffsetBytes, storage.PackedOffsetKeysBytes);
    }

    [Theory]
    [InlineData(new[] { 0, 1, 8, 27, 64 })]
    [InlineData(new[] { 0, 3, 8, 15, 24, 35, 48, 63 })]
    public void AnalyzeInteger_MeasuresPowerLawsWithBothIndexOrigins(int[] values)
    {
        IntAnalysisReport<int> report = IntAnalyzer<int>.Analyze(values, TestContext.Current.CancellationToken);

        Assert.Equal(ModelType.PowerLaw, report.Models.SelectedModel.Type);
        Assert.Equal(values.Length, report.PowerLawResiduals.SampleCount);
        Assert.InRange(report.PowerLawResiduals.RootMeanSquareError, 0.0d, 1e-12d);
    }

    private static IntAnalysisReport<ulong> Analyze(ulong[] values) => IntAnalyzer<ulong>.Analyze(values, TestContext.Current.CancellationToken);
}