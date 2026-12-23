using Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Analyzer.UI.Tests.Features.AnalyzeFile;

public class AnalyzeFileTests
{
    [Fact]
    public async Task AnalyzeCommand_SelectedFile_ParsesAnalyzesAndShowsResult()
    {
        using TempFile file = TempFile.Create("1\n2\n3\n");
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        AnalyzeFileViewModel analyzeFile = viewModel.AnalyzeFile;
        await analyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        List<AnalysisRunState> states = new List<AnalysisRunState>();
        AnalysisRunState? closedAt = null;
        analyzeFile.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AnalyzeFileViewModel.AnalysisState))
                states.Add(analyzeFile.AnalysisState);
        };

        analyzeFile.CloseRequested += (_, _) => closedAt ??= analyzeFile.AnalysisState;

        await analyzeFile.AnalyzeCommand.ExecuteAsync(null);

        Assert.Equal([AnalysisRunState.Parsing, AnalysisRunState.Analyzing, AnalysisRunState.Succeeded], states);
        Assert.Equal(AnalysisRunState.Succeeded, closedAt);
        Assert.Equal("Complete", analyzeFile.Status);
        Assert.True(analyzeFile.HasSuccessfulAnalysis);
        Assert.False(analyzeFile.HasPendingAnalysis);
        Assert.False(viewModel.ShowNoData);
        Assert.NotEmpty(viewModel.SummaryTab.Display.Cards);
        Assert.NotEmpty(viewModel.SummaryTab.SummaryChart.Series);
        Assert.NotNull(analyzeFile.LastAnalysisDuration);
        Assert.StartsWith("Analysis complete in ", viewModel.Status.Message, StringComparison.Ordinal);
        Assert.True(viewModel.IsStatusOk);
    }

    [Fact]
    public async Task AnalyzeCommand_NumericFileAsString_UsesOrdinalStringAnalysis()
    {
        using TempFile file = TempFile.Create("10\n2\n10\n");
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        viewModel.AnalyzeFile.SelectedDataType = StorageType.String;

        await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);

        Assert.Equal(StorageType.Byte, viewModel.AnalyzeFile.DetectedDataType);
        Assert.Equal(StorageType.String, viewModel.AnalyzeFile.EffectiveStorageType);
        Assert.Equal("Complete", viewModel.AnalyzeFile.Status);
        Assert.Equal("2", FindHighlight(viewModel, "Unique").Value);
        Assert.False(viewModel.IsSegmentsTabVisible);
        Assert.False(viewModel.IsBitsTabVisible);
    }

    [Fact]
    public async Task AnalyzeCommand_LargeInput_PublishesSampleThenFullResult()
    {
        using TempFile file = TempFile.Create(Enumerable.Range(0, 400));
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        viewModel.AnalyzeFile.SampleThreshold = 100;
        viewModel.AnalyzeFile.SampleSize = 40;
        List<int?> published = new List<int?>();
        List<AnalysisRunState> states = new List<AnalysisRunState>();
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.PublishedAnalysis))
                published.Add(viewModel.PublishedAnalysis!.SampledValueCount);
        };

        viewModel.AnalyzeFile.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(AnalyzeFileViewModel.AnalysisState))
                return;

            states.Add(viewModel.AnalyzeFile.AnalysisState);

            // Switching views while the sample is shown must survive the refinement.
            if (viewModel.AnalyzeFile.AnalysisState == AnalysisRunState.Refining)
                viewModel.SelectedTabIndex = 2;
        };

        await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);

        Assert.Equal([40, null], published);
        Assert.Contains(AnalysisRunState.Refining, states);
        Assert.Equal(AnalysisRunState.Succeeded, viewModel.AnalyzeFile.AnalysisState);
        Assert.False(viewModel.IsSampledResult);
        Assert.Equal(2, viewModel.SelectedTabIndex);
        Assert.Contains(viewModel.SummaryTab.Display.Cards, static card => card is { Name: "Unique", Value: "400" });
    }

    [Fact]
    public async Task AnalyzeCommand_RefiningLargeInput_ReportsProgressInStatusBar()
    {
        using TempFile file = TempFile.Create(Enumerable.Range(0, 4000));
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        viewModel.AnalyzeFile.SampleThreshold = 1000;
        viewModel.AnalyzeFile.SampleSize = 500;
        string? refiningStatus = null;
        viewModel.AnalyzeFile.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AnalyzeFileViewModel.AnalysisState) && viewModel.AnalyzeFile.IsRefining)
            {
                refiningStatus = viewModel.Status.Message;
                Assert.True(viewModel.Status.HasProgress);
                Assert.Equal("Sample · 500 of 4,000 values", viewModel.PublishedAnalysis!.SampleText);
            }
        };

        await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);

        Assert.Equal("Showing a sample · analyzing all values · 0 %", refiningStatus);
        Assert.False(viewModel.IsSampledResult);
        Assert.False(viewModel.Status.HasProgress);
    }

    [Theory]
    [InlineData("", true, "blank · skipped")]
    [InlineData("# header", true, "comment · skipped")]
    [InlineData(" # not a comment", false, "comment · skipped")]
    [InlineData("42", false, "comment · skipped")]
    public void FilePreviewLine_BlankCommentOrValueLine_SkipsOnlyBlankAndComment(string text, bool skipped, string label)
    {
        FilePreviewLine line = new FilePreviewLine("1", text);

        Assert.Equal(skipped, line.IsSkipped);
        Assert.Equal(label, line.SkippedText);
    }

    [Fact]
    public async Task SegmentSizeInput_ChangedAfterSuccess_RetainsPreviousResult()
    {
        using TempFile file = TempFile.Create("1\n2\n3\n");
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        AnalyzeFileViewModel analyzeFile = viewModel.AnalyzeFile;
        await analyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await analyzeFile.AnalyzeCommand.ExecuteAsync(null);
        Assert.Equal(AnalysisRunState.Succeeded, analyzeFile.AnalysisState);

        analyzeFile.SegmentSizeInput++;

        Assert.Equal(AnalysisRunState.Ready, analyzeFile.AnalysisState);
        Assert.True(analyzeFile.HasPendingAnalysis);
        Assert.False(analyzeFile.HasSuccessfulAnalysis);
        Assert.False(viewModel.ShowNoData);
        Assert.True(viewModel.IsShowingPreviousResult);
        Assert.NotEmpty(viewModel.SummaryTab.Display.Cards);
        Assert.NotEmpty(viewModel.SummaryTab.SummaryChart.Series);
    }

    [Fact]
    public async Task AnalyzeCommand_EmptyFile_ShowsDetailedFailure()
    {
        using TempFile file = TempFile.Create(string.Empty);
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        AnalyzeFileViewModel analyzeFile = viewModel.AnalyzeFile;

        await analyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await analyzeFile.AnalyzeCommand.ExecuteAsync(null);

        Assert.Equal("Failed", analyzeFile.Status);
        Assert.Contains("No values were found", analyzeFile.DetailedSummary, StringComparison.Ordinal);
        Assert.True(analyzeFile.HasDetailedSummary);
        Assert.Equal(AnalysisRunState.Failed, analyzeFile.AnalysisState);
    }

    [Fact]
    public async Task SelectFilePathAsync_NumericFile_ScansWithoutAnalyzing()
    {
        using TempFile file = TempFile.Create("0\n256\n");
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        AnalyzeFileViewModel analyzeFile = viewModel.AnalyzeFile;

        await analyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);

        Assert.Equal(StorageType.UInt16, analyzeFile.DetectedDataType);
        Assert.Equal(StorageType.UInt16, analyzeFile.EffectiveStorageType);
        Assert.Equal("UInt16", analyzeFile.DetectedDataTypeText);
        Assert.Equal("UTF-8", analyzeFile.DetectedEncodingText);
        Assert.Equal(2, analyzeFile.PhysicalLineCount);
        Assert.Equal(2, analyzeFile.ValueCount);
        Assert.Equal(AnalysisRunState.Ready, analyzeFile.AnalysisState);
        Assert.Equal("Ready", analyzeFile.Status);
        Assert.True(analyzeFile.HasSelectedFile);
        Assert.True(analyzeFile.HasPendingAnalysis);
        Assert.True(viewModel.ShowNoData);
        Assert.False(analyzeFile.HasSuccessfulAnalysis);
        Assert.Empty(viewModel.SummaryTab.Display.Cards);
    }

    [Fact]
    public async Task SelectFilePathAsync_FileWithManyLines_PreviewsFirstLines()
    {
        using TempFile file = TempFile.Create("10\n20\n\n30\n40\n50\n60\n70\n");
        using MainWindowViewModel viewModel = ViewModels.CreateMain();

        await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);

        Assert.True(viewModel.AnalyzeFile.HasPreview);
        Assert.Equal("first 6 lines", viewModel.AnalyzeFile.PreviewCaption);
        Assert.Equal(["10", "20", "", "30", "40", "50"], viewModel.AnalyzeFile.PreviewLines.Select(static line => line.Text), StringComparer.Ordinal);
        Assert.Equal(["1", "2", "3", "4", "5", "6"], viewModel.AnalyzeFile.PreviewLines.Select(static line => line.Number), StringComparer.Ordinal);
        Assert.EndsWith(" B", viewModel.AnalyzeFile.SelectedFileDetails, StringComparison.Ordinal);
        Assert.StartsWith(file.FilePath, viewModel.AnalyzeFile.SelectedFileDetails, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(StorageType.None, false, false, false)]
    [InlineData(StorageType.Int32, true, true, true)]
    [InlineData(StorageType.Double, true, false, true)]
    [InlineData(StorageType.String, false, false, false)]
    public void SelectedDataType_ChangedBeforeScan_UpdatesCapabilitiesWithoutShowingTabs(StorageType dataType, bool expectsSegments, bool expectsBits, bool expectsBucketConfiguration)
    {
        using MainWindowViewModel viewModel = ViewModels.CreateMain();

        viewModel.AnalyzeFile.SelectedDataType = dataType;

        Assert.Equal(expectsSegments, viewModel.AnalyzeFile.SupportsSegments);
        Assert.False(viewModel.IsSegmentsTabVisible);
        Assert.False(viewModel.IsBitsTabVisible);
        Assert.Equal(expectsBucketConfiguration, viewModel.DistributionTab.CanConfigureBuckets);
        Assert.Equal(expectsBits, viewModel.SegmentsTab.CanMergeSegments);
    }

    private static SummaryCardViewModel FindHighlight(MainWindowViewModel viewModel, string name) => Assert.Single(viewModel.SummaryTab.Display.Cards, stat => stat.Name == name);
}