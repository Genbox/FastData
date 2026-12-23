using Avalonia;
using Genbox.FastData.Analyzer.UI.Settings;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Library.Benchmarking;

namespace Genbox.FastData.Analyzer.UI.Tests.Settings;

public class SettingsTests
{
    private static readonly AnalyzerDefaults Defaults = new AnalyzerDefaults(4096, 0.75d, 16, 7, 120);

    [Fact]
    public async Task SelectFilePathAsync_FixedSegmentSize_ReplacesRecommendedSize()
    {
        using TempFile file = TempFile.Create(Enumerable.Range(0, 20_000));
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        viewModel.AnalyzeFile.FixedSegmentSize = 512;

        await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);

        Assert.Equal(512, viewModel.AnalyzeFile.SegmentSize);
    }

    [Fact]
    public async Task ExecuteAsync_RequestExceedsItsTimeout_ThrowsTimeoutException()
    {
        await using BenchmarkExecutionQueue queue = new BenchmarkExecutionQueue((_, token) =>
        {
            token.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            token.ThrowIfCancellationRequested();
            throw new InvalidOperationException("The timeout did not stop the request.");
        });

        BenchmarkExecutionRequest request = new BenchmarkExecutionRequest("source", "Lookup", new[] { 1 }, [true], false, new BenchmarkRunSettings(1, 1, 1, 1));

        TimeoutException exception = await Assert.ThrowsAsync<TimeoutException>(() => queue.ExecuteAsync(request, TestContext.Current.CancellationToken));
        Assert.Contains("1-second", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MainWindowViewModel_SavedSettingsAtStartup_AppliesValidValuesOnly()
    {
        RecordingSettingsStore store = new RecordingSettingsStore(new AppSettings { Defaults = new UserDefaults { BenchmarkSampleCount = 2, MergeThreshold = 4.0d, BenchmarkTimeoutSeconds = 15, MostSignificantBitFirst = false } });
        using AppPreferencesService theme = new AppPreferencesService(new Application(), store);
        theme.Initialize();
        using MainWindowViewModel viewModel = ViewModels.CreateMain(themeService: theme);

        Assert.Equal(2, viewModel.RecommendationsTab.SampleCount);
        Assert.False(viewModel.BitsTab.MostSignificantBitFirst);
        Assert.Equal(new SegmentMergeConfig().MergeThreshold, viewModel.SegmentsTab.MergeThreshold);
        Assert.Equal(15, viewModel.RecommendationsTab.TimeoutSeconds);
        Assert.Null(viewModel.AnalyzeFile.FixedSegmentSize);
    }

    [Fact]
    public async Task SaveCommand_ChangedSettings_AppliesAndPersistsSettings()
    {
        RecordingSettingsStore store = new RecordingSettingsStore();
        using AppPreferencesService theme = new AppPreferencesService(new Application(), store);
        theme.Initialize();
        RecordingWindowService windows = new RecordingWindowService();
        using MainWindowViewModel viewModel = ViewModels.CreateMain(windowService: windows, themeService: theme);

        viewModel.OpenSettingsCommand.Execute(null);
        SettingsViewModel settings = Assert.Single(windows.Settings);
        bool closed = false;
        settings.CloseRequested += (_, _) => closed = true;
        settings.MergeThresholdInput = 0.5m;
        settings.UseAutomaticBucketCount = false;
        settings.BucketCountInput = 24;
        settings.SampleCountInput = 3;
        settings.TimeoutSecondsInput = 30;
        settings.UseRecommendedSegmentSize = false;
        settings.SegmentSizeInput = 2048;
        settings.SelectedBitOrderIndex = 1;
        await settings.SaveCommand.ExecuteAsync(null);

        Assert.True(closed);
        Assert.False(viewModel.BitsTab.MostSignificantBitFirst);
        Assert.Equal(0.5d, viewModel.SegmentsTab.MergeThreshold);
        Assert.False(viewModel.DistributionTab.UseAutomaticBucketCount);
        Assert.Equal(24, viewModel.DistributionTab.BucketCount);
        Assert.Equal(3, viewModel.RecommendationsTab.SampleCount);
        Assert.Equal(30, viewModel.RecommendationsTab.TimeoutSeconds);
        Assert.Equal(2048, viewModel.AnalyzeFile.FixedSegmentSize);
        UserDefaults saved = Assert.IsType<UserDefaults>(store.Saved?.Defaults);
        Assert.Equal(30, saved.BenchmarkTimeoutSeconds);
        Assert.False(saved.MostSignificantBitFirst);

        SettingsViewModel reopened = new SettingsViewModel(saved, Defaults, static _ => Task.CompletedTask);
        Assert.Equal(1, reopened.SelectedBitOrderIndex);
        reopened.RestoreDefaultsCommand.Execute(null);
        Assert.Equal(0, reopened.SelectedBitOrderIndex);
        Assert.Null(reopened.CreateDefaults().MostSignificantBitFirst);
    }

    [Fact]
    public void RestoreDefaultsCommand_ChangedSettings_RestoresDefaults()
    {
        SettingsViewModel viewModel = new SettingsViewModel(new UserDefaults { BenchmarkSampleCount = 3, BucketCount = 20 }, Defaults, static _ => Task.CompletedTask);
        Assert.False(viewModel.UseAutomaticBucketCount);
        Assert.True(viewModel.SaveCommand.CanExecute(null));

        viewModel.RestoreDefaultsCommand.Execute(null);

        Assert.True(viewModel.SaveCommand.CanExecute(null));
        Assert.True(viewModel.UseRecommendedSegmentSize);
        Assert.True(viewModel.UseAutomaticBucketCount);
        Assert.Equal(7m, viewModel.SampleCountInput);
        Assert.Equal(120m, viewModel.TimeoutSecondsInput);
    }

    [Fact]
    public void CreateDefaults_ChangedInputs_StoresOnlyDifferences()
    {
        SettingsViewModel viewModel = new SettingsViewModel(new UserDefaults(), Defaults, static _ => Task.CompletedTask);

        Assert.True(viewModel.UseRecommendedSegmentSize);
        Assert.True(viewModel.UseAutomaticBucketCount);
        Assert.Equal(0.75m, viewModel.MergeThresholdInput);
        Assert.Equal(7m, viewModel.SampleCountInput);
        Assert.Equal(120m, viewModel.TimeoutSecondsInput);
        Assert.Equal(0, viewModel.SelectedBitOrderIndex);
        UserDefaults unchanged = viewModel.CreateDefaults();
        Assert.Null(unchanged.SegmentSize);
        Assert.Null(unchanged.MergeThreshold);
        Assert.Null(unchanged.BucketCount);
        Assert.Null(unchanged.BenchmarkSampleCount);
        Assert.Null(unchanged.BenchmarkTimeoutSeconds);
        Assert.Null(unchanged.MostSignificantBitFirst);

        viewModel.UseRecommendedSegmentSize = false;
        viewModel.SegmentSizeInput = 1024;
        viewModel.MergeThresholdInput = 0.5m;
        viewModel.UseAutomaticBucketCount = false;
        viewModel.BucketCountInput = 40;
        viewModel.SampleCountInput = 3;
        viewModel.TimeoutSecondsInput = 30;
        viewModel.SelectedBitOrderIndex = 1;
        UserDefaults changed = viewModel.CreateDefaults();

        Assert.Equal(1024, changed.SegmentSize);
        Assert.Equal(0.5d, changed.MergeThreshold);
        Assert.Equal(40, changed.BucketCount);
        Assert.Equal(3, changed.BenchmarkSampleCount);
        Assert.Equal(30, changed.BenchmarkTimeoutSeconds);
        Assert.False(changed.MostSignificantBitFirst);
    }
}