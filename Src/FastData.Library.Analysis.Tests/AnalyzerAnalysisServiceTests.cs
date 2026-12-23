using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Segments;

namespace Genbox.FastData.Library.Analysis.Tests;

public class AnalyzerAnalysisServiceTests
{
    [Fact]
    public void AnalyzeValues_SingleFloatingPointSegment_ReusesOverallReport()
    {
        double[] values = Enumerable.Range(0, SegmentAnalysisConfig.MinimumSegmentSize).Select(static value => value + 0.5d).ToArray();
        AnalyzerAnalysisService service = new AnalyzerAnalysisService();

        FloatingPointAnalyzerAnalysisResult<double> result = Assert.IsType<FloatingPointAnalyzerAnalysisResult<double>>(service.AnalyzeValues(values, 4096, TestContext.Current.CancellationToken));

        FloatSegmentReport<double> segment = Assert.Single(result.Segments);
        Assert.Equal(0, segment.SegmentIndex);
        Assert.Equal(0, segment.StartIndex);
        Assert.Equal(values.Length, segment.EndIndex);
        Assert.Equal(values[0], segment.Analysis.Values.Min);
        Assert.Equal(values[^1], segment.Analysis.Values.Max);
        Assert.Same(result.OverallAnalysis, segment.Analysis);
        Assert.Equal(result.OverallAnalysis.Models.SelectedModel, segment.SelectedModel);
        Assert.Equal(segment.SelectedModel.RecognitionScore, result.SegmentSummary.AverageRecognitionScore);
        Assert.Equal(segment.SelectedModel.RecognitionScore, result.SegmentSummary.MinimumRecognitionScore);
        Assert.Equal(segment.SelectedModel.Type, result.SegmentSummary.DominantModel);
        Assert.Equal(values.Length, result.SegmentSummary.DominantModelValueCount);
    }

    [Fact]
    public void AnalyzeValues_SingleIntegerSegment_ReusesOverallReport()
    {
        int[] values = Enumerable.Range(0, SegmentAnalysisConfig.MinimumSegmentSize).ToArray();
        AnalyzerAnalysisService service = new AnalyzerAnalysisService();

        IntegerAnalyzerAnalysisResult<int> result = Assert.IsType<IntegerAnalyzerAnalysisResult<int>>(service.AnalyzeValues(values, 4096, TestContext.Current.CancellationToken));

        IntSegmentReport<int> segment = Assert.Single(result.Segments);
        Assert.Equal(0, segment.SegmentIndex);
        Assert.Equal(0, segment.StartIndex);
        Assert.Equal(values.Length, segment.EndIndex);
        Assert.Equal(values[0], segment.Analysis.Values.Min);
        Assert.Equal(values[^1], segment.Analysis.Values.Max);
        Assert.Same(result.OverallAnalysis, segment.Analysis);
        Assert.Equal(result.OverallAnalysis.Models.SelectedModel, segment.SelectedModel);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void AnalyzeValues_NonFiniteValue_ThrowsArgumentException(double nonFinite)
    {
        double[] doubles = [1.0d, nonFinite, 2.0d];
        float[] floats = [1.0f, (float)nonFinite, 2.0f];
        AnalyzerAnalysisService service = new AnalyzerAnalysisService();

        Assert.Throws<ArgumentException>(() => service.AnalyzeValues(doubles, 4096, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => service.AnalyzeValues(floats, 4096, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AnalyzeValues_IntegerValues_ReportsIncreasingProgressToCompletion()
    {
        int[] values = Enumerable.Range(0, 8192).Select(static value => value * 3).ToArray();
        RecordingProgress progress = new RecordingProgress();

        new AnalyzerAnalysisService().AnalyzeValues(values, 256, progress, TestContext.Current.CancellationToken);

        double[] reports = progress.Values;
        Assert.Equal(0.3d, reports[0]);
        Assert.Equal(1.0d, reports[^1]);
        Assert.Equal(reports.Order(), reports);
        Assert.Contains(reports, static value => value is > 0.3d and < 0.9d);
    }

    [Fact]
    public void AnalyzeValues_StringValues_ReportsProgressToCompletion()
    {
        RecordingProgress progress = new RecordingProgress();

        new AnalyzerAnalysisService().AnalyzeValues(new[] { "a", "bb", "ccc" }, 256, progress, TestContext.Current.CancellationToken);

        Assert.Equal([0.3d, 1.0d], progress.Values);
    }

    [Fact]
    public void EnsureFitsMemoryBudget_EstimateAboveBudget_ThrowsInvalidOperationException()
    {
        AnalyzerAnalysisService service = new AnalyzerAnalysisService(new AnalyzerAnalysisConfig { PeakMemoryBudgetBytes = 16L * 1024L * 1024L });

        service.EnsureFitsMemoryBudget(TypeCode.Int32, 0, 0);
        Assert.Throws<InvalidOperationException>(() => service.EnsureFitsMemoryBudget(TypeCode.Int32, 1, 0));
    }

    [Theory]
    [InlineData(TypeCode.Byte, 7)]
    [InlineData(TypeCode.Int32, 16)]
    [InlineData(TypeCode.Int64, 28)]
    [InlineData(TypeCode.Single, 20)]
    [InlineData(TypeCode.Double, 36)]
    public void EstimatePeakMemoryBytes_NumericValues_IncludesWorkingStorage(TypeCode typeCode, int perValueBytes)
    {
        const int valueCount = 10;

        long estimatedBytes = AnalyzerAnalysisConfig.EstimatePeakMemoryBytes(typeCode, valueCount, 0);

        Assert.Equal((16L * 1024L * 1024L) + (valueCount * perValueBytes), estimatedBytes);
    }

    private sealed class RecordingProgress : IProgress<double>
    {
        private readonly Lock _lock = new Lock();
        private readonly List<double> _values = new List<double>();

        public double[] Values
        {
            get
            {
                lock (_lock)
                    return _values.ToArray();
            }
        }

        public void Report(double value)
        {
            lock (_lock)
                _values.Add(value);
        }
    }
}