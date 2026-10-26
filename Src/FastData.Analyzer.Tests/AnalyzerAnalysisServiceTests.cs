using Genbox.FastData.Analyzer.Analysis.Reports;
using Genbox.FastData.Analyzer.Orchestration;
using Genbox.FastData.Analyzer.Segments;
using Genbox.FastData.Data.Import.Enums;
using Genbox.FastData.Data.Import.Models;

namespace Genbox.FastData.Analyzer.Tests;

public class AnalyzerAnalysisServiceTests
{
    [Fact]
    public void AnalyzeValues_OneWholeIntegerSegmentReusesOverallReport()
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

    [Fact]
    public void AnalyzeValues_OneWholeFloatingPointSegmentReusesOverallReportAndPreservesSummary()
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
    public void AnalyzeValues_ReportsProgressForwardToCompletion()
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
    public void AnalyzeValues_StringProgressEndsAtCompletion()
    {
        RecordingProgress progress = new RecordingProgress();

        new AnalyzerAnalysisService().AnalyzeValues(new[] { "a", "bb", "ccc" }, 256, progress, TestContext.Current.CancellationToken);

        Assert.Equal([0.3d, 1.0d], progress.Values);
    }

    [Theory]
    [InlineData(StorageType.Byte, 7)]
    [InlineData(StorageType.Int32, 16)]
    [InlineData(StorageType.Int64, 28)]
    [InlineData(StorageType.Single, 20)]
    [InlineData(StorageType.Double, 36)]
    public void EstimatePeakMemoryBytes_NumericDataUsesCurrentWorkingStorage(StorageType storageType, int perValueBytes)
    {
        const int valueCount = 10;
        FileScanResult scanResult = new FileScanResult("unused.txt", TextEncoding.Utf8, storageType, valueCount, valueCount, 0);

        long estimatedBytes = AnalyzerAnalysisConfig.EstimatePeakMemoryBytes(scanResult, storageType);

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