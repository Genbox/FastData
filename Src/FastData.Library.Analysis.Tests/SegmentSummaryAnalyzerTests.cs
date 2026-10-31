using Genbox.FastData.Library.Analysis.Analysis;
using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Modeling;
using Genbox.FastData.Library.Analysis.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Analysis.Stats;
using Genbox.FastData.Library.Analysis.Tests.Misc;

namespace Genbox.FastData.Library.Analysis.Tests;

public class SegmentSummaryAnalyzerTests
{
    [Fact]
    public void AnalyzeInteger_AggregatesRecognitionScoreAndWeightsDominantModelByValues()
    {
        IntMergedSegmentReport[] segments =
        [
            new IntMergedSegmentReport(0, 0, 0, 10, ModelType.Linear, 0.8d, 0.7d),
            new IntMergedSegmentReport(1, 2, 10, 40, ModelType.UniformRandom, 0.4d, 0.3d)
        ];

        SegmentSummaryStats summary = SegmentSummaryAnalyzer.AnalyzeInteger(segments, TestContext.Current.CancellationToken);

        Assert.Equal(2, summary.RegionCount);
        Assert.Equal(0.6d, summary.AverageRecognitionScore, 12);
        Assert.Equal(0.3d, summary.MinimumRecognitionScore);
        Assert.Equal(ModelType.UniformRandom, summary.DominantModel);
        Assert.Equal(30, summary.DominantModelValueCount);
    }

    [Fact]
    public void AnalyzeFloatingPoint_AggregatesSegmentReports()
    {
        FloatSegmentReport<double>[] segments =
        [
            CreateFloatSegment(0, 0, 4, new ModelFit(ModelType.Exponential, 0.9d, 0.9d)),
            CreateFloatSegment(1, 4, 14, new ModelFit(ModelType.PowerLaw, 0.8d, 0.7d))
        ];

        SegmentSummaryStats summary = SegmentSummaryAnalyzer.AnalyzeFloatingPoint(segments, TestContext.Current.CancellationToken);

        Assert.Equal(2, summary.RegionCount);
        Assert.Equal(0.8d, summary.AverageRecognitionScore, 12);
        Assert.Equal(0.7d, summary.MinimumRecognitionScore);
        Assert.Equal(ModelType.PowerLaw, summary.DominantModel);
        Assert.Equal(10, summary.DominantModelValueCount);
    }

    private static FloatSegmentReport<double> CreateFloatSegment(int segmentIndex, int startIndex, int endIndex, ModelFit selectedFit)
    {
        ModelFit noLinear = new ModelFit(ModelType.Linear, 0.0d, 0.0d);
        ModelFit noExponential = new ModelFit(ModelType.Exponential, 0.0d, 0.0d);
        ModelFit noPowerLaw = new ModelFit(ModelType.PowerLaw, 0.0d, 0.0d);
        ModelFit noUniformRandom = new ModelFit(ModelType.UniformRandom, 0.0d, 0.0d);
        ModelFitSet models = new ModelFitSet(noLinear, noExponential, noPowerLaw, noUniformRandom).WithCandidate(selectedFit);
        int count = endIndex - startIndex;
        FloatAnalysisReport<double> analysis = new FloatAnalysisReport<double>(new FloatValueStats<double>(startIndex, endIndex - 1, 0.0d, 0.0d, count), default, default, models, new LinearRankModel(count, count - 1, 0.0d, 0.0d, 0), default, default, default);
        return new FloatSegmentReport<double>(segmentIndex, startIndex, endIndex, null, analysis);
    }
}