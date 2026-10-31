using System.Numerics;
using Genbox.FastData.Library.Analysis.Analysis;
using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Modeling;
using Genbox.FastData.Library.Analysis.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Analysis.Stats;
using Genbox.FastData.Library.TestData;

namespace Genbox.FastData.Library.Analysis.Tests;

public class FloatAnalyzerAnalysisTests
{
    [Fact]
    public void Analyze_RecognizesLinearFloatingPointData()
    {
        AssertRecognizesLinear(DataGenerator.GenerateLinear<float>(512));
        AssertRecognizesLinear(DataGenerator.GenerateLinear<double>(512));
    }

    [Fact]
    public void Analyze_RecognizesShiftedExponentialAcrossTranslations()
    {
        double[] negativeValues = DataGenerator.GenerateShiftedExponential(256, -1000.0d);
        double[] positiveValues = DataGenerator.GenerateShiftedExponential(256, 1000.0d);
        FloatAnalysisReport<double> negative = Analyze(negativeValues);
        FloatAnalysisReport<double> positive = Analyze(positiveValues);

        Assert.Equal(ModelType.Exponential, negative.Models.SelectedModel.Type);
        Assert.Equal(ModelType.Exponential, positive.Models.SelectedModel.Type);
        ModelFit negativeExponential = negative.Models.GetCandidate(ModelType.Exponential);
        ModelFit positiveExponential = positive.Models.GetCandidate(ModelType.Exponential);
        Assert.True(negativeExponential.RecognitionScore > 0.95d);
        Assert.True(positiveExponential.RecognitionScore > 0.95d);
        Assert.True(negativeExponential.Score > 1.0d - 1e-10d);
        Assert.True(positiveExponential.Score > 1.0d - 1e-10d);
        Assert.InRange(Math.Abs(negativeExponential.RecognitionScore - positiveExponential.RecognitionScore), 0.0d, 1e-8d);
    }

    [Theory]
    [InlineData(2.0d)]
    [InlineData(0.5d)]
    public void Analyze_RecognizesConvexAndConcavePowerLaws(double exponent)
    {
        double[] values = DataGenerator.GeneratePowerLaw(256, exponent);
        FloatAnalysisReport<double> report = Analyze(values);
        ModelFit powerLaw = report.Models.GetCandidate(ModelType.PowerLaw);

        Assert.Equal(ModelType.PowerLaw, report.Models.SelectedModel.Type);
        Assert.True(powerLaw.RecognitionScore > 0.95d);
        Assert.True(powerLaw.Score > 1.0d - 1e-10d);
    }

    [Fact]
    public void Analyze_RecognizesUniformRandomData()
    {
        double[] values = DataGenerator.GenerateUniformRandom(512);
        FloatAnalysisReport<double> report = Analyze(values);
        ModelFit uniformRandom = report.Models.GetCandidate(ModelType.UniformRandom);

        Assert.Equal(ModelType.UniformRandom, report.Models.SelectedModel.Type);
        Assert.True(uniformRandom.RecognitionScore > 0.65d);
    }

    [Fact]
    public void Analyze_ClassifiesAlternatingGapSequenceAsOther()
    {
        double[] values = new double[256];

        for (int i = 1; i < values.Length; i++)
            values[i] = values[i - 1] + ((i & 1) == 0 ? 1.0d : 10.0d);

        FloatAnalysisReport<double> report = Analyze(values);

        Assert.Equal(ModelType.Other, report.Models.SelectedModel.Type);
    }

    [Theory]
    [InlineData(new[] { 0.0d, 1.0d })]
    [InlineData(new[] { 0.0d, 1.0d, 3.0d })]
    public void Analyze_ClassifiesSmallSamplesAsOther(double[] values)
    {
        FloatAnalysisReport<double> report = Analyze(values);

        Assert.Equal(ModelType.Other, report.Models.SelectedModel.Type);
        Assert.All(report.Models.Candidates.ToArray(), static fit =>
        {
            Assert.True(double.IsFinite(fit.RecognitionScore));
            Assert.True(double.IsFinite(fit.Score));
        });
        Assert.True(double.IsFinite(report.Models.SelectedModel.RecognitionScore));
        Assert.True(double.IsFinite(report.Models.SelectedModel.Score));
    }

    [Fact]
    public void Analyze_CalculatesExactMeanRelativeGapEntropyBeyond256Gaps()
    {
        const double CommonGapProbability = 0.75d;
        const double RareGapProbability = 0.25d;
        double[] gaps = new double[1024];
        Array.Fill(gaps, 1.0d, 0, 768);
        Array.Fill(gaps, 25.0d, 768, 256);
        double[] values = CreateValues(gaps);
        double expectedEntropy = -(CommonGapProbability * Math.Log2(CommonGapProbability)) - (RareGapProbability * Math.Log2(RareGapProbability));
        FloatAnalysisReport<double> report = Analyze(values);

        Assert.Equal(expectedEntropy, report.Gaps.Entropy);
    }

    [Fact]
    public void Analyze_MeasuresQuantileDeviationAndBucketDispersion()
    {
        double[] values = [0.0d, 0.1d, 0.2d, 0.3d, 1.0d];
        FloatBucketStats buckets = Analyze(values).Buckets;

        Assert.Equal(0.45d, buckets.MaximumQuantileDeviation, 12);
        Assert.Equal(0.8d, buckets.OccupancyDispersion, 12);
    }

    [Fact]
    public void AnalyzeSegment_SetsNormalizedGapFromPreviousSegment()
    {
        double[] values = [0.0d, 1.0d, 2.0d, 3.0d];
        FloatAnalyzer<double> analyzer = new FloatAnalyzer<double>();

        FloatSegmentReport<double> first = analyzer.AnalyzeSegment(values, 0, 0, 2, TestContext.Current.CancellationToken);
        FloatSegmentReport<double> second = analyzer.AnalyzeSegment(values, 1, 2, 2, TestContext.Current.CancellationToken);

        Assert.Null(first.NormalizedGapFromPreviousSegment);
        Assert.Equal(1.0d / 3.0d, second.NormalizedGapFromPreviousSegment!.Value, 12);
    }

    [Fact]
    public void AnalyzeFloatingPoint_FitsStoredIndexesOnALinearProgression()
    {
        double[] values = [-4.0d, -1.0d, 2.0d, 5.0d, 8.0d];
        LinearRankModel model = FloatAnalyzer<double>.Analyze(values, TestContext.Current.CancellationToken).RankPrediction;
        int[] predictions = values.Select(value => model.PredictIndex((value + 4.0d) / 12.0d)).ToArray();

        Assert.Equal([0, 1, 2, 3, 4], predictions);
        Assert.Equal(0.0d, model.MeanAbsoluteError);
        Assert.Equal(0, model.MaximumAbsoluteError);
    }

    [Fact]
    public void AnalyzeFloatingPoint_ReportsForwardLinearResiduals()
    {
        double[] values = [0.0d, 1.0d, 4.0d];
        CurveResidualStats residuals = FloatAnalyzer<double>.Analyze(values, TestContext.Current.CancellationToken).LinearResiduals;

        Assert.Equal(3, residuals.SampleCount);
        Assert.Equal(Math.Sqrt(1.0d / 72.0d), residuals.RootMeanSquareError, 12);
        Assert.Equal(1.0d / 6.0d, residuals.MaximumAbsoluteError, 12);
        Assert.Equal(1.0d / 36.0d, residuals.MaximumCumulativeResidual, 12);
    }

    private static FloatAnalysisReport<T> Analyze<T>(T[] values) where T : struct, IFloatingPointIeee754<T> => FloatAnalyzer<T>.Analyze(values, TestContext.Current.CancellationToken);

    private static void AssertRecognizesLinear<T>(T[] values) where T : struct, IFloatingPointIeee754<T>
    {
        FloatAnalysisReport<T> report = Analyze(values);

        Assert.Equal([ModelType.Linear, ModelType.Exponential, ModelType.PowerLaw, ModelType.UniformRandom], report.Models.Candidates.ToArray().Select(static candidate => candidate.Type));
        Assert.Equal(values.Length, report.Values.Count);
        Assert.Equal(ModelType.Linear, report.Models.SelectedModel.Type);
        Assert.True(report.Models.SelectedModel.RecognitionScore > 0.95d);
        Assert.True(report.Gaps.CoefficientOfVariation < 1e-10d);
    }

    private static double[] CreateValues(ReadOnlySpan<double> gaps)
    {
        double[] values = new double[gaps.Length + 1];

        for (int i = 0; i < gaps.Length; i++)
            values[i + 1] = values[i] + gaps[i];

        return values;
    }
}