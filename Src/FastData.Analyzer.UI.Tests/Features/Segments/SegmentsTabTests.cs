using System.Globalization;
using Genbox.FastData.Analyzer.UI.Features.Segments;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Library.Import.Enums;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;

namespace Genbox.FastData.Analyzer.UI.Tests.Features.Segments;

public class SegmentsTabTests
{
    [Fact]
    public async Task AnalyzeCommand_FloatingPointFile_DisplaysEverySegmentWithoutMerging()
    {
        using TempFile file = TempFile.Create(Enumerable.Range(0, SegmentAnalysisConfig.MinimumSegmentSize * 2).Select(static i => i.ToString(CultureInfo.InvariantCulture) + ".123456789"));
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        viewModel.AnalyzeFile.SelectedDataType = StorageType.Double;

        await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);

        Assert.Equal("Complete", viewModel.AnalyzeFile.Status);
        Assert.True(viewModel.SegmentsTab.HasSegmentAnalysis);
        Assert.False(viewModel.SegmentsTab.CanMergeSegments);
        Assert.Empty(viewModel.SegmentsTab.SegmentsChart.Sections);
        LineSeries<ObservablePoint>[] lines = viewModel.SegmentsTab.SegmentsChart.Series.OfType<LineSeries<ObservablePoint>>().ToArray();
        Assert.Equal(2, lines.Length);
        ChartToolTipPoint firstPoint = Assert.IsAssignableFrom<ChartToolTipPoint>(lines[0].Values!.First());
        Assert.Equal("0.123456789", firstPoint.ToolTipRows[1].Value);
        ChartToolTipPoint lastPoint = Assert.IsAssignableFrom<ChartToolTipPoint>(lines[1].Values!.Last());
        Assert.StartsWith("Segment S1 · ", lastPoint.ToolTipTitle, StringComparison.Ordinal);
        Assert.Equal("511", lastPoint.ToolTipRows[0].Value);
        Assert.All(viewModel.SegmentsTab.MergedSegmentsView, static segment => Assert.Equal("1", segment.SegmentCount));
        Assert.Equal(["0.123457 - 255.123", "256.123 - 511.123"], viewModel.SegmentsTab.MergedSegmentsView.Select(static segment => segment.Values), StringComparer.Ordinal);
    }

    [Fact]
    public async Task AnalyzeCommand_IntegerFile_DisplaysContiguousMergedSegments()
    {
        const int ValueCount = 512;
        using TempFile file = TempFile.Create(Enumerable.Range(0, ValueCount));
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        SegmentsTabViewModel segmentsTab = viewModel.SegmentsTab;
        viewModel.AnalyzeFile.SegmentSizeInput = 256;

        await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);

        Assert.Equal("Complete", viewModel.AnalyzeFile.Status);
        SummaryStatViewModel segments = Assert.Single(segmentsTab.SegmentSummaryCardsView, static card => card.Name == "Segments");
        Assert.True(segmentsTab.HasSegmentAnalysis);
        Assert.Empty(segmentsTab.SegmentsUnavailableMessage);
        Assert.Equal("2", segments.Value);
        Assert.NotEmpty(segmentsTab.MergedSegmentsView);
        Assert.Empty(segmentsTab.SegmentsChart.Sections);

        // Model-colored lines use the full value range without a strip below the data.
        Assert.True(segmentsTab.SegmentsChart.Series.Length >= segmentsTab.MergedSegmentsView.Count);
        Assert.Equal(0.0d, segmentsTab.SegmentsChart.YAxes[0].MinLimit);
        ChartToolTipPoint firstPoint = Assert.IsAssignableFrom<ChartToolTipPoint>(segmentsTab.SegmentsChart.Series.OfType<LineSeries<ObservablePoint>>().First().Values!.First());
        Assert.StartsWith("Segment S0 · ", firstPoint.ToolTipTitle, StringComparison.Ordinal);
        Assert.Equal(["Index", "Value", "Confidence"], firstPoint.ToolTipRows.Select(static row => row.Label), StringComparer.Ordinal);
        Assert.Equal("0", firstPoint.ToolTipRows[0].Value);
        Assert.Equal("0", firstPoint.ToolTipRows[1].Value);

        int nextStartIndex = 0;
        int totalValueCount = 0;

        foreach (MergedSegmentViewModel segment in segmentsTab.MergedSegmentsView)
        {
            string[] range = segment.Range.Split(" - ");
            Assert.Equal(2, range.Length);

            int startIndex = int.Parse(range[0], CultureInfo.InvariantCulture);
            int endIndex = int.Parse(range[1], CultureInfo.InvariantCulture);
            int valueCount = int.Parse(segment.ValueCount, NumberStyles.AllowThousands, CultureInfo.InvariantCulture);

            Assert.Equal(nextStartIndex, startIndex);
            Assert.Equal(valueCount, (endIndex - startIndex) + 1);

            nextStartIndex = endIndex + 1;
            totalValueCount += valueCount;
        }

        Assert.Equal(ValueCount, nextStartIndex);
        Assert.Equal(ValueCount, totalValueCount);
    }
}