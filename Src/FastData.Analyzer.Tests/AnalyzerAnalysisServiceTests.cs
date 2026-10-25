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

        IntegerAnalyzerAnalysisResult<int> result = Assert.IsType<IntegerAnalyzerAnalysisResult<int>>(
            service.AnalyzeValues(values, 4096, TestContext.Current.CancellationToken));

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

        FloatingPointAnalyzerAnalysisResult<double> result = Assert.IsType<FloatingPointAnalyzerAnalysisResult<double>>(
            service.AnalyzeValues(values, 4096, TestContext.Current.CancellationToken));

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
}