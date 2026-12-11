using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;
using Genbox.FastData.Analyzer.UI.Presentation;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Analyzer.UI.Tests.Shell;

public class ProjectionFailureIsolationTests
{
    [Fact]
    public async Task ApplyReportAsync_DistributionFailurePreservesCoreAndSuccessfulSegments()
    {
        AnalysisResult original = await CreateIntegerResultAsync();
        int distributionCalls = 0;
        int mergeCalls = 0;
        AnalysisResult result = original with
        {
            CreateDistribution = _ =>
            {
                distributionCalls++;
                throw new InvalidOperationException("Distribution projection failure.");
            },
            IntegerSegments = original.IntegerSegments! with
            {
                Merge = (config, token) =>
                {
                    mergeCalls++;
                    return original.IntegerSegments.Merge(config, token);
                }
            }
        };
        using MainWindowViewModel viewModel = CreateMainWindowViewModel();
        viewModel.AnalyzeFile.AnalysisState = AnalysisRunState.Analyzing;

        await viewModel.ApplyReportAsync(result, AnalysisTestData.CreateScan(result), TestContext.Current.CancellationToken);

        Assert.True(viewModel.HasAnalysisResult);
        Assert.Equal(1, distributionCalls);
        Assert.Equal(1, mergeCalls);
        Assert.Equal("Analyzing...", viewModel.Status.Message);
        viewModel.AnalyzeFile.AnalysisState = AnalysisRunState.Succeeded;
        Assert.Equal("Distribution failed", viewModel.Status.Message);
        Assert.Equal("Distribution projection failure.", viewModel.Status.Detail);
        Assert.Equal("Complete", viewModel.AnalyzeFile.Status);
        Assert.Empty(viewModel.AnalyzeFile.DetailedSummary);
        Assert.Equal("Distribution projection failure.", viewModel.DistributionTab.Error?.Detail);
        Assert.NotEmpty(viewModel.SummaryTab.Display.Cards);
        Assert.NotEmpty(viewModel.BitsTab.BitStatusView);
        Assert.True(viewModel.SegmentsTab.HasSegmentAnalysis);
        Assert.NotEmpty(viewModel.SegmentsTab.MergedSegmentsView);
        Assert.Empty(viewModel.DistributionTab.Display.Stats);
    }

    [Fact]
    public async Task ApplyReportAsync_SegmentFailurePreservesCoreAndSuccessfulDistribution()
    {
        AnalysisResult original = await CreateIntegerResultAsync();
        int distributionCalls = 0;
        int mergeCalls = 0;
        AnalysisResult result = original with
        {
            CreateDistribution = options =>
            {
                distributionCalls++;
                return original.CreateDistribution(options);
            },
            IntegerSegments = original.IntegerSegments! with
            {
                Merge = (_, token) =>
                {
                    token.ThrowIfCancellationRequested();
                    mergeCalls++;
                    throw new InvalidOperationException("Segment projection failure.");
                }
            }
        };
        using MainWindowViewModel viewModel = CreateMainWindowViewModel();

        await viewModel.ApplyReportAsync(result, AnalysisTestData.CreateScan(result), TestContext.Current.CancellationToken);

        Assert.True(viewModel.HasAnalysisResult);
        Assert.Equal(1, distributionCalls);
        Assert.Equal(1, mergeCalls);
        Assert.Equal("Merge failed", viewModel.Status.Message);
        Assert.Equal("Segment projection failure.", viewModel.Status.Detail);
        Assert.Equal("Segment projection failure.", viewModel.SegmentsTab.Error?.Detail);
        Assert.NotEmpty(viewModel.SummaryTab.Display.Cards);
        Assert.NotEmpty(viewModel.BitsTab.BitStatusView);
        Assert.NotEmpty(viewModel.DistributionTab.Display.Stats);
        Assert.False(viewModel.SegmentsTab.HasSegmentAnalysis);
        Assert.Equal((string?)"Segment projection failure.", (string?)viewModel.SegmentsTab.SegmentsUnavailableMessage);
    }

    private static MainWindowViewModel CreateMainWindowViewModel()
    {
        MainWindowViewModel viewModel = ViewModels.CreateMain();
        viewModel.AnalyzeFile.SelectedDataType = StorageType.Int32;
        return viewModel;
    }

    private static Task<AnalysisResult> CreateIntegerResultAsync()
    {
        int[] values = Enumerable.Range(0, SegmentAnalysisConfig.MinimumSegmentSize).ToArray();
        return new AnalyzerFileAnalysisService().AnalyzeAsync(values, SegmentAnalysisConfig.MinimumSegmentSize, null, TestContext.Current.CancellationToken);
    }
}