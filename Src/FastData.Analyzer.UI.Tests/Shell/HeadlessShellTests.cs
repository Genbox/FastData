using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Genbox.FastData.Library.Benchmarking;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Analyzer.UI.Features.Recommendations;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Analyzer.UI.Presentation.Controls;
using Genbox.FastData.Analyzer.UI.Presentation.Tables;
using Genbox.FastData.Analyzer.UI.Settings;
using Genbox.FastData.Analyzer.UI.Shell;
using Genbox.FastData.Analyzer.UI.Tests.Code;
using Genbox.FastData.Enums;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using static Genbox.FastData.Analyzer.UI.Tests.Code.HeadlessSessionFixture;

namespace Genbox.FastData.Analyzer.UI.Tests.Shell;

/// <summary>Drives real windows with keyboard and pointer input in a headless Avalonia session.</summary>
[Collection(HeadlessCollection.Name)]
public class HeadlessShellTests(HeadlessSessionFixture fixture)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The test awaits the benchmark it starts in the headless window.")]
    public Task MainWindow_CancelOrCloseStopsActiveBenchmark(bool close) => fixture.RunAsync(async () =>
    {
        using TempFile file = TempFile.Create([1, 3, 5, 7]);
        using ManualResetEventSlim wait = new ManualResetEventSlim();
        bool stopped = false;
        TaskCompletionSource started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using BenchmarkExecutionQueue queue = new BenchmarkExecutionQueue((_, token) =>
        {
            started.SetResult();

            try
            {
                wait.Wait(token);
                throw new InvalidOperationException("Execution should be canceled.");
            }
            finally
            {
                stopped = true;
            }
        });
        using BenchmarkService service = new BenchmarkService(queue);
        using MainWindowViewModel viewModel = ViewModels.CreateMain(benchmarkService: service);
        MainWindow window = new MainWindow { DataContext = viewModel };

        try
        {
            window.Show();
            await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
            await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);
            await viewModel.RecommendationsTab.PlanningTask;
            RecommendationRowViewModel row = viewModel.RecommendationsTab.Recommendations.Single(static item => item.StructureType == StructureType.Conditional);
            Task benchmark = viewModel.RecommendationsTab.BenchmarkRecommendationAsync(row, TestContext.Current.CancellationToken);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            if (close)
                window.Close();
            else
                viewModel.RecommendationsTab.CancelBenchmarkCommand.Execute(null);
            await benchmark;
            Assert.True(stopped);
            Assert.False(row.IsBenchmarking);
            Assert.False(row.MeasurementDetails.HasBenchmarkResult);
            Assert.False(row.MeasurementDetails.HasBenchmarkError);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Analyze_KeyboardShortcutsAndSidebarToggleDriveTheShell() => fixture.RunAsync(async () =>
    {
        using TempFile file = TempFile.Create(Enumerable.Range(0, 3000).Select(static value => value * 3));
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        MainWindow window = new MainWindow { DataContext = viewModel, Width = 1280, Height = 800 };

        try
        {
            ShowFocused(window);
            Assert.True(viewModel.ShowNoData);

            await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
            await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(viewModel.HasAnalysisResult);

            window.KeyPressQwerty(PhysicalKey.Digit3, RawInputModifiers.Control);
            Assert.Equal(2, viewModel.SelectedTabIndex);
            window.KeyPressQwerty(PhysicalKey.Digit5, RawInputModifiers.Control);
            Assert.Equal(4, viewModel.SelectedTabIndex);
            window.KeyPressQwerty(PhysicalKey.Digit1, RawInputModifiers.Control);
            Assert.Equal(0, viewModel.SelectedTabIndex);

            Button navToggle = window.GetVisualDescendants().OfType<Button>().First(static button => button.Classes.Contains("navToggle"));
            Click(window, navToggle);
            Assert.True(viewModel.IsNavCollapsed);
            Click(window, navToggle);
            Assert.False(viewModel.IsNavCollapsed);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task SegmentsTable_SortHeaderClickSortsRowsByMinimumFit() => fixture.RunAsync(async () =>
    {
        using TempFile file = TempFile.Create(Enumerable.Range(0, 4000).Select(static value => value < 2000 ? value : value * value));
        using MainWindowViewModel viewModel = ViewModels.CreateMain();
        MainWindow window = new MainWindow { DataContext = viewModel, Width = 1280, Height = 900 };

        try
        {
            window.Show();
            await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
            await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);
            viewModel.SelectedTabIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Assert.True(viewModel.SegmentsTab.HasSegmentAnalysis);
            Button header = FindNamed<Button>(window, "minimumFitSortHeader");

            Click(window, header);
            Assert.Equal(SortDirection.Ascending, viewModel.SegmentsTab.MinimumFitSort.Direction);
            double[] ascending = viewModel.SegmentsTab.SegmentRowsView.Select(static row => row.MinimumConfidenceValue).ToArray();
            Assert.Equal(ascending.Order(), ascending);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task GeneratedCodeWindow_SwitchesLanguagesAndShowsTheSource() => fixture.RunAsync(async () =>
    {
        TaskCompletionSource<string> generated = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
#pragma warning disable VSTHRD003 // The test completes this source after observing the loading UI.
        using GeneratedCodeViewModel viewModel = new GeneratedCodeViewModel(StructureType.HashTable, async (language, _) =>
            new GeneratedFastDataSource(language == GeneratedLanguage.CSharp ? await generated.Task : $"// {language} source", new BenchmarkPlanResult(StructureType.HashTable, StructureType.HashTable, null, [])));
#pragma warning restore VSTHRD003
        GeneratedCodeWindow window = new GeneratedCodeWindow { DataContext = viewModel };

        try
        {
            window.Show();
            Task loading = viewModel.LoadingTask;
            Dispatcher.UIThread.RunJobs();
            BusySpinner spinner = FindNamed<BusySpinner>(window, "generationSpinner");
            Assert.True(spinner.IsEffectivelyVisible);
            generated.SetResult("// CSharp source");
            await loading;
            Dispatcher.UIThread.RunJobs();
            Assert.False(spinner.IsEffectivelyVisible);
            TextEditor source = FindNamed<TextEditor>(window, "sourceText");
            Assert.Equal("// CSharp source", source.Text);

            ListBoxItem rust = window.GetVisualDescendants().OfType<ListBoxItem>().First(static item => item.DataContext is GeneratedLanguageOption { Name: "Rust" });
            Click(window, rust);
            await viewModel.LoadingTask;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("FastDataLookup.rs", viewModel.SuggestedFileName);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task GeneratedCodeWindow_HighlightsAllLanguagesInBothThemes() => fixture.RunAsync(async () =>
    {
        using GeneratedCodeViewModel viewModel = new GeneratedCodeViewModel(StructureType.Array, (language, _) => Task.FromResult(new GeneratedFastDataSource(language switch
        {
            GeneratedLanguage.CSharp => "// Generated lookup\npublic static bool Contains(int key) => key == 42;\nprivate const string Name = \"lookup\";",
            GeneratedLanguage.CPlusPlus => "// Generated lookup\nstatic bool contains(int key) { return key == 42; }\nconst char* name = \"lookup\";",
            _ => "// Generated lookup\npub fn contains(key: i32) -> bool { key == 42 }\nconst NAME: &str = \"lookup\";"
        }, new BenchmarkPlanResult(StructureType.Array, StructureType.Array, null, []))));
        GeneratedCodeWindow window = new GeneratedCodeWindow { DataContext = viewModel };

        try
        {
            window.Show();
            await viewModel.LoadSelectedAsync();
            TextEditor editor = FindNamed<TextEditor>(window, "sourceText");

            foreach (ThemeVariant theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                window.RequestedThemeVariant = theme;

                foreach (GeneratedLanguageOption language in GeneratedCodeViewModel.Languages)
                {
                    viewModel.SelectedLanguage = language;

                    await Wait.UntilAsync(() =>
                    {
                        window.UpdateLayout();
                        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                        return editor.TextArea.TextView.VisualLines.SelectMany(static line => line.Elements)
                                     .Select(static element => element.TextRunProperties.ForegroundBrush)
                                     .OfType<ISolidColorBrush>().Select(static brush => brush.Color).Distinct().Skip(2).Any();
                    }, true);

                    Assert.Equal(viewModel.Source, editor.Text);
                    editor.SelectAll();
                    Assert.Equal(viewModel.Source, editor.SelectedText);
                    editor.Select(0, 0);
                }
            }
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task SettingsWindow_ShowsInputErrorsOnTheFieldsAndBlocksSaving() => fixture.RunAsync(() =>
    {
        SettingsViewModel viewModel = new SettingsViewModel(new UserDefaults(), new AnalyzerDefaults(4096, 0.75d, 16, 7, 120), static _ => Task.CompletedTask);
        SettingsWindow window = new SettingsWindow { DataContext = viewModel };

        try
        {
            ShowFocused(window);
            NumericUpDown samples = FindNamed<NumericUpDown>(window, "sampleCount");
            NumericUpDown segmentSize = FindNamed<NumericUpDown>(window, "segmentSize");
            Button save = FindNamed<Button>(window, "saveButton");
            Assert.True(save.IsEffectivelyEnabled);

            viewModel.SampleCountInput = 1.5m;
            Dispatcher.UIThread.RunJobs();
            Assert.True(DataValidationErrors.GetHasErrors(samples));
            Assert.Equal("Samples per benchmark must be a whole number.", Assert.Single(DataValidationErrors.GetErrors(samples)!).ToString());
            Assert.False(save.IsEffectivelyEnabled);

            viewModel.SampleCountInput = 3m;
            Dispatcher.UIThread.RunJobs();
            Assert.False(DataValidationErrors.GetHasErrors(samples));
            Assert.True(save.IsEffectivelyEnabled);

            // A field that is disabled by its checkbox is never in error; enabling it reveals the problem.
            viewModel.SegmentSizeInput = null;
            Dispatcher.UIThread.RunJobs();
            Assert.False(DataValidationErrors.GetHasErrors(segmentSize));
            viewModel.UseRecommendedSegmentSize = false;
            Dispatcher.UIThread.RunJobs();
            Assert.True(DataValidationErrors.GetHasErrors(segmentSize));
            Assert.False(save.IsEffectivelyEnabled);
        }
        finally
        {
            window.Close();
        }

        return Task.CompletedTask;
    });

    [Fact]
    public Task StartScreen_RecentFileRowsOpenAndRemoveTheirFile() => fixture.RunAsync(async () =>
    {
        using TempFile file = TempFile.Create([1, 2, 3]);
        RecordingSettingsStore store = new RecordingSettingsStore(new AppSettings { RecentFiles = [file.FilePath] });
        using AppPreferencesService preferences = new AppPreferencesService(new Application(), store);
        preferences.Initialize();
        RecordingWindowService windows = new RecordingWindowService();
        using MainWindowViewModel viewModel = ViewModels.CreateMain(windowService: windows, themeService: preferences);
        MainWindow window = new MainWindow { DataContext = viewModel };

        try
        {
            ShowFocused(window);
            Button open = window.GetVisualDescendants().OfType<Button>().Single(static button => button.Classes.Contains("recentFile"));
            Click(window, open);
            await Wait.UntilAsync(() => viewModel.AnalyzeFile.HasSelectedFile, true);
            Assert.Equal(1, windows.AnalyzeFileShown);

            Button remove = window.GetVisualDescendants().OfType<Button>().Single(static button => AutomationProperties.GetName(button)?.StartsWith("Remove ", StringComparison.Ordinal) == true);
            Click(window, remove);
            await Wait.UntilAsync(() => !viewModel.HasRecentFiles, true);
            Assert.Empty(store.Saved!.RecentFiles);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task MainWindow_RestoresAndSavesItsPlacement() => fixture.RunAsync(() =>
    {
        RecordingSettingsStore store = new RecordingSettingsStore(new AppSettings { Window = new WindowPlacement(40, 60, 1000, 700, true) });
        using AppPreferencesService settings = new AppPreferencesService(Application.Current!, store);
        settings.Initialize();
        MainWindow window = new MainWindow { DataContext = ViewModels.CreateMain() };
        window.RestorePlacement(settings);

        window.Show();
        Assert.Equal(1000, window.Width);
        Assert.Equal(700, window.Height);
        Assert.Equal(WindowState.Maximized, window.WindowState);

        window.Close();

        WindowPlacement saved = Assert.IsType<WindowPlacement>(store.Saved?.Window);
        Assert.True(saved.IsMaximized);
        Assert.Equal(1000, saved.Width);
        Assert.Equal(700, saved.Height);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ChartPanel_ResetIsGreyedOutUntilZoomedAndHiddenWhenTheChartCannotZoom() => fixture.RunAsync(async () =>
    {
        ChartViewModel chart = new ChartViewModel();
        chart.Update([new LineSeries<double> { Values = [1.0d, 3.0d, 2.0d] }], [new Axis()], [new Axis()]);
        ChartPanel panel = new ChartPanel { Title = "Test", Chart = chart };
        Window window = new Window { Content = panel, Width = 600, Height = 400 };

        try
        {
            ShowFocused(window);
            Button reset = FindNamed<Button>(panel, ChartPanel.PartResetButton);
            Assert.True(reset.IsVisible);
            Assert.False(reset.IsEffectivelyEnabled);

            // Reset stays greyed out until the view moves away from where it started.
            chart.XAxes[0].MinLimit = 0.5d;
            chart.XAxes[0].MaxLimit = 1.5d;
            await Wait.UntilAsync(() =>
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                return reset.IsEffectivelyEnabled;
            }, true);
            Click(window, reset);
            Assert.False(chart.IsZoomed);
            Assert.False(reset.IsEffectivelyEnabled);

            panel.ZoomMode = ZoomAndPanMode.None;
            Assert.False(reset.IsVisible);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The test starts planning and code loading on this UI context.")]
    public Task RecommendationsTable_ViewCodeButtonUsesTheWorker() => fixture.RunAsync(async () =>
    {
        using TempFile file = TempFile.Create([1, 3, 5, 7]);
        SourceWorkerClient worker = new SourceWorkerClient();
        RecordingWindowService windows = new RecordingWindowService();
        using MainWindowViewModel viewModel = ViewModels.CreateMain(windowService: windows, benchmarkService: worker);
        MainWindow window = new MainWindow { DataContext = viewModel, Width = 1400, Height = 900 };

        try
        {
            ShowFocused(window);
            await viewModel.AnalyzeFile.SelectFilePathAsync(file.FilePath, TestContext.Current.CancellationToken);
            await viewModel.AnalyzeFile.AnalyzeCommand.ExecuteAsync(null);
            await viewModel.RecommendationsTab.PlanningTask;
            window.KeyPressQwerty(PhysicalKey.Digit5, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();

            Assert.NotNull(viewModel.RecommendationsTab.SelectedRecommendation);

            Click(window, FindNamed<Button>(window, "viewCodeButton"));
            GeneratedCodeViewModel code = Assert.Single(windows.GeneratedCode);
            GeneratedCodeWindow sourceWindow = new GeneratedCodeWindow { DataContext = code };
            ShowFocused(sourceWindow);
            await code.LoadingTask;
            sourceWindow.Close();
            Assert.Contains("FastDataLookup", code.Source, StringComparison.Ordinal);

            RecommendationRowViewModel unsupported = Assert.Single(viewModel.RecommendationsTab.RecommendationsView, static row => !row.IsSupported);
            ListBox table = FindNamed<ListBox>(window, "recommendationList");
            table.ScrollIntoView(unsupported);
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            ListBoxItem unsupportedItem = table.GetVisualDescendants().OfType<ListBoxItem>().Single(item => ReferenceEquals(item.DataContext, unsupported));
            Click(window, unsupportedItem);
            Assert.Same(unsupported, viewModel.RecommendationsTab.SelectedRecommendation);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), static block => block.IsEffectivelyVisible && block.Text == "Single value requires one unique key.");
            Assert.False(FindNamed<Button>(window, "viewCodeButton").IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    });

    /// <summary>Answers plan requests with a minimal applicable plan and source requests with a fixed snippet.</summary>
    private sealed class SourceWorkerClient : IBenchmarkService
    {
        public async Task<GeneratedFastDataSource> GetSourceAsync(BenchmarkDataset dataset, StructureType structure, GeneratedLanguage language, CancellationToken token = default) =>
            new GeneratedFastDataSource("public static class FastDataLookup {}", await PlanAsync(dataset, structure, token));

        public Task<BenchmarkPlanResult> PlanAsync(BenchmarkDataset dataset, StructureType structure, CancellationToken token = default)
        {
            StructureType actual = structure == StructureType.Auto ? StructureType.HashTable : structure;
            return Task.FromResult(structure == StructureType.SingleValue
                ? BenchmarkPlanResult.Inapplicable(structure, "Single value requires one unique key.")
                : new BenchmarkPlanResult(structure, actual, new GenerationMemoryInfo(64, false, "Layout.", []), []));
        }

        public Task<BenchmarkResult> BenchmarkAsync(BenchmarkDataset dataset, StructureType structure, BenchmarkWorkloadSpec workload, BenchmarkRunSettings settings, CancellationToken token = default) => throw new NotSupportedException();
    }
}