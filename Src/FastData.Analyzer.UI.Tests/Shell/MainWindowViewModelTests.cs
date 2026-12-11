using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;
using Genbox.FastData.Analyzer.UI.Features.Recommendations;
using Genbox.FastData.Analyzer.UI.Settings;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Analyzer.UI.Tests.Shell;

public class MainWindowViewModelTests
{
    [Fact]
    public async Task ShowView_SwitchesOnlyToViewsTheDataTypeShows()
    {
        using TempFile file = TempFile.Create("alpha\nbeta\ngamma\n");
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);

        viewModel.ShowViewCommand.Execute(1);
        Assert.Equal(0, viewModel.SelectedTabIndex);
        viewModel.ShowViewCommand.Execute(3);
        Assert.Equal(0, viewModel.SelectedTabIndex);
        viewModel.ShowViewCommand.Execute(2);
        Assert.Equal(2, viewModel.SelectedTabIndex);
        viewModel.ShowViewCommand.Execute(4);
        Assert.Equal(4, viewModel.SelectedTabIndex);
    }

    [Fact]
    public async Task SegmentSettings_AreShownOnlyOnSegmentsAndDistribution()
    {
        using TempFile file = TempFile.Create(Enumerable.Range(0, 300));
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
        await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);
        List<string?> changes = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        bool[] shown = new bool[5];

        for (int tab = 0; tab < shown.Length; tab++)
        {
            viewModel.SelectedTabIndex = tab;
            shown[tab] = viewModel.HasSegmentSettings;
        }

        Assert.Equal([false, true, true, false, false], shown);
        Assert.Contains(nameof(MainWindowViewModel.HasSegmentSettings), changes, StringComparer.Ordinal);
        Assert.Contains(nameof(MainWindowViewModel.HasMergeThreshold), changes, StringComparer.Ordinal);
    }

    [Fact]
    public async Task OpenFilePathAsync_ShowsTheDialogWithTheFileScanned()
    {
        using TempFile file = TempFile.Create("1\n2");
        RecordingWindowService windows = new RecordingWindowService();
        using MainWindowViewModel viewModel = ViewModels.CreateMain(windowService: windows);

        await viewModel.OpenFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);

        Assert.Equal(1, windows.AnalyzeFileShown);
        Assert.Equal(file.FilePath, viewModel.AnalyzeFile.SelectedFilePath);
        Assert.True(viewModel.AnalyzeFile.HasPendingAnalysis);
    }

    [Fact]
    public async Task Analysis_PublishesWhileRecentFilePersistenceIsPending()
    {
        using TempFile file = TempFile.Create("1\n2\n3");
        DeferredSettingsStore store = new DeferredSettingsStore();
        using AppPreferencesService service = new AppPreferencesService(new Application(), store);
        using MainWindowViewModel viewModel = ViewModels.CreateMain(themeService: service);

        try
        {
            await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
            Task analysis = viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);
            await store.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
            await analysis.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

            Assert.True(viewModel.HasAnalysisResult);
            Assert.Equal(AnalysisRunState.Succeeded, viewModel.AnalyzeFile.AnalysisState);
            Assert.Equal(file.FilePath, Assert.Single(service.RecentFiles));
            Assert.False(viewModel.RecentFileSaveTask.IsCompleted);
        }
        finally
        {
            store.Complete.TrySetResult();
            await viewModel.RecentFileSaveTask;
        }
    }

    private sealed class DeferredSettingsStore : IAppSettingsStore
    {
        internal TaskCompletionSource Started { get; } = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Complete { get; } = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public AppSettings Load() => new AppSettings();

        [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The test owns the TaskCompletionSource or task being awaited; awaiting it is how the test sequences the operation.")]
        public Task SaveAsync(AppSettings settings, CancellationToken token = default)
        {
            Started.TrySetResult();
            return Complete.Task;
        }
    }
}