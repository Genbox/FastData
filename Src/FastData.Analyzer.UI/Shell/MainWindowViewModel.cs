using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Genbox.FastData.Library.Benchmarking;
using Genbox.FastData.Library.Analysis.Metadata;
using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;
using Genbox.FastData.Analyzer.UI.Features.Bits;
using Genbox.FastData.Analyzer.UI.Features.Distribution;
using Genbox.FastData.Analyzer.UI.Features.Recommendations;
using Genbox.FastData.Analyzer.UI.Features.Segments;
using Genbox.FastData.Analyzer.UI.Features.Summary;
using Genbox.FastData.Analyzer.UI.Presentation;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Analyzer.UI.Settings;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Analyzer.UI.Shell;

internal sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private const int SegmentsTabIndex = 1;
    private const int DistributionTabIndex = 2;
    private const int RecommendationsTabIndex = 4;
    private readonly AnalyzerDefaults _analyzerDefaults;
    private readonly AppPreferencesService _themeService;
    private readonly IAnalyzerWindowService _windowService;
    private bool _disposed;
    private FeatureError? _settingsError;

    internal MainWindowViewModel(IFileSelectionPicker fileSelectionPicker,
                                 AnalyzerFileAnalysisService analysisService,
                                 IAnalyzerWindowService windowService,
                                 AppPreferencesService themeService,
                                 IBenchmarkService benchmarkService,
                                 SegmentAnalysisConfig segmentAnalysisConfig,
                                 SegmentMergeConfig segmentMergeConfig,
                                 AnalyzerUiOptions uiOptions,
                                 int benchmarkTimeoutSeconds)
    {
        _windowService = windowService;
        _themeService = themeService;
        _analyzerDefaults = new AnalyzerDefaults(segmentAnalysisConfig.SegmentSize, segmentMergeConfig.MergeThreshold, uiOptions.DefaultDistributionBucketCount,
            BenchmarkRunSettings.DefaultSampleCount, benchmarkTimeoutSeconds);
        IsNavCollapsed = themeService.IsNavCollapsed;
        SummaryTab = new SummaryTabViewModel();
        SegmentsTab = new SegmentsTabViewModel(segmentMergeConfig);
        DistributionTab = new DistributionTabViewModel(uiOptions);
        BitsTab = new BitsTabViewModel();
        RecommendationsTab = new RecommendationsTabViewModel(benchmarkService);
        AnalyzeFile = new AnalyzeFileViewModel(fileSelectionPicker, analysisService, segmentAnalysisConfig, ApplyReportAsync);
        RecommendationsTab.ShowGeneratedCodeRequested = viewModel => _windowService.ShowGeneratedCode(viewModel);
        SubscribeToChildren();
        UpdateValueCategoryCapabilities();
        ApplyChartPalette();

        ApplyUserDefaults(themeService.UserDefaults);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NavToggleText))]
    public partial bool IsNavCollapsed { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnalysisResult), nameof(ShowNoData), nameof(IsSampledResult), nameof(HasSegmentSettings), nameof(HasMergeThreshold),
        nameof(SegmentSizeText), nameof(ShortcutHint), nameof(IsShowingPreviousResult))]
    public partial PublishedAnalysisInfo? PublishedAnalysis { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSegmentSettings), nameof(HasMergeThreshold))]
    public partial int SelectedTabIndex { get; set; }

    public AnalyzeFileViewModel AnalyzeFile { get; }
    public SummaryTabViewModel SummaryTab { get; }
    public SegmentsTabViewModel SegmentsTab { get; }
    public DistributionTabViewModel DistributionTab { get; }
    public BitsTabViewModel BitsTab { get; }
    public RecommendationsTabViewModel RecommendationsTab { get; }
    internal Task RecentFileSaveTask { get; private set; } = Task.CompletedTask;
    public AppTheme CurrentTheme => _themeService.CurrentTheme;
    public bool IsSystemTheme => CurrentTheme == AppTheme.System;
    public bool IsLightTheme => CurrentTheme == AppTheme.Light;
    public bool IsDarkTheme => CurrentTheme == AppTheme.Dark;
    public string ThemeButtonText => $"Theme: {CurrentTheme}. Click for {GetNextTheme(CurrentTheme)}.";
    public string NavToggleText => IsNavCollapsed ? "Expand sidebar" : "Collapse sidebar";
    public bool HasAnalysisResult => PublishedAnalysis != null;
    public bool ShowNoData => !HasAnalysisResult;
    public bool IsSampledResult => PublishedAnalysis?.IsSampled == true;

    public bool IsStatusOk => Status is { IsBusy: false, HasDetails: false };
    public string SegmentSizeText => $"Segment size {AnalyzeFile.SegmentSize.ToInvariant("N0")}";
    public string MergeThresholdText => $"Merge threshold {SegmentsTab.MergeThreshold.ToInvariant("0.00")}";

    /// <summary>Segment size and merge threshold only affect Segments and Distribution, so the status bar shows them on those views.</summary>
    public bool HasSegmentSettings => HasAnalysisResult && IsSegmentsTabVisible && SelectedTabIndex is SegmentsTabIndex or DistributionTabIndex;

    public bool HasMergeThreshold => HasSegmentSettings && SegmentsTab.CanMergeSegments;

    /// <summary>True while the window is too narrow for the full layout; secondary chrome such as the product name and shortcut hint is hidden.</summary>
    public bool IsCompactLayout { get; private set; }

    [SuppressMessage("Major Code Smell", "S2365:Properties should not make collection or array copies", Justification = "XAML binds this property; each read re-checks the saved paths so files deleted since the last notification disappear.")]
    public IReadOnlyList<RecentFileViewModel> RecentFiles => _themeService.RecentFiles.Where(File.Exists).Select(path => new RecentFileViewModel(path, OpenRecentFileCommand, RemoveRecentFileCommand)).ToArray();

    public bool HasRecentFiles => RecentFiles.Count > 0;
    public string ShortcutHint => HasAnalysisResult ? "Ctrl+O analyze another file" : "Ctrl+O analyze a file";
    public bool IsShowingPreviousResult => HasAnalysisResult && AnalyzeFile.HasPendingAnalysis;
    public bool IsSegmentsTabVisible => PublishedAnalysis is {} published && AnalyzerTypeMetadata.Get(published.DataType).SupportsSegments;
    public bool IsBitsTabVisible => PublishedAnalysis is {} published && AnalyzerTypeMetadata.Get(published.DataType).SupportsBits;

    public ShellStatus Status
    {
        get
        {
            if (AnalyzeFile.IsRefining)
                return new ShellStatus(AnalyzeFile.Status, IsBusy: true, Progress: AnalyzeFile.RefineProgress);
            if (AnalyzeFile.IsBusy)
                return new ShellStatus(AnalyzeFile.Status, IsBusy: true);

            // Analysis takes precedence; benchmarks only run once the full analysis has been published.
            if (RecommendationsTab.IsBenchmarking)
                return new ShellStatus(RecommendationsTab.BenchmarkProgressText, IsBusy: true, Progress: RecommendationsTab.HasBenchmarkProgress ? RecommendationsTab.BenchmarkProgress : null);
            if (RecommendationsTab.IsPlanning)
                return new ShellStatus(RecommendationsTab.PlanningProgressText, IsBusy: true, Progress: RecommendationsTab.PlanningProgress);
            if (AnalyzeFile.AnalysisState is AnalysisRunState.Failed or AnalysisRunState.Canceled)
                return new ShellStatus(AnalyzeFile.Status, AnalyzeFile.DetailedSummary);
            if ((SegmentsTab.Error ?? DistributionTab.Error ?? _settingsError) is {} error)
                return new ShellStatus(error.Status, error.Detail);
            if (!AnalyzeFile.HasSuccessfulAnalysis)
                return new ShellStatus(AnalyzeFile.Status, AnalyzeFile.DetailedSummary);
            return new ShellStatus(AnalyzeFile.LastAnalysisDuration is {} duration ? $"Analysis complete in {AnalyzerNumberFormat.FormatDuration(duration.TotalNanoseconds)}" : "Complete");
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        AnalyzeFile.PropertyChanged -= OnAnalyzeFilePropertyChanged;
        SegmentsTab.PropertyChanged -= OnSegmentsPropertyChanged;
        DistributionTab.PropertyChanged -= OnDistributionPropertyChanged;
        RecommendationsTab.PropertyChanged -= OnRecommendationsPropertyChanged;

        _themeService.PropertyChanged -= OnThemeServicePropertyChanged;

        AnalyzeFile.Dispose();
        SegmentsTab.Dispose();
        DistributionTab.Dispose();
        RecommendationsTab.Dispose();
        CycleThemeCommand.Cancel();
        OpenRecentFileCommand.Cancel();
        RemoveRecentFileCommand.Cancel();
        ToggleNavCommand.Cancel();
    }

    /// <summary>Switches to a view by its position in the navigation; hidden views are ignored.</summary>
    [RelayCommand]
    private void ShowView(int index)
    {
        bool available = HasAnalysisResult && index switch
        {
            1 => IsSegmentsTabVisible,
            3 => IsBitsTabVisible,
            >= 0 and <= RecommendationsTabIndex => true,
            _ => false
        };

        if (available)
            SelectedTabIndex = index;
    }

    /// <summary>Opens the Analyze File dialog with a recent file already scanned.</summary>
    [RelayCommand]
    private Task OpenRecentFileAsync(RecentFileViewModel? recentFile, CancellationToken token) => recentFile == null ? Task.CompletedTask : OpenFilePathAsync(recentFile.FilePath, token);

    /// <summary>Opens the Analyze File dialog with <paramref name="filePath" /> already scanned (recent files and drag and drop).</summary>
    internal async Task OpenFilePathAsync(string filePath, CancellationToken token = default)
    {
        _windowService.ShowAnalyzeFile(AnalyzeFile);

        try
        {
            await AnalyzeFile.SelectFilePathAsync(filePath, token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // Selecting another file or closing the dialog canceled the scan.
        }
    }

    /// <summary>Cancels what the status bar shows as running: the analysis, the benchmarks, or recommendation planning.</summary>
    [RelayCommand]
    private void CancelActiveWork()
    {
        if (AnalyzeFile.IsBusy)
            AnalyzeFile.CancelAnalyzeCommand.Execute(null);
        else if (RecommendationsTab.IsBenchmarking)
            RecommendationsTab.CancelBenchmarkCommand.Execute(null);
        else
            RecommendationsTab.CancelPlanning();
    }

    /// <summary>Opens the Settings dialog on the saved defaults; saving applies and persists them.</summary>
    [RelayCommand]
    private void OpenSettings() => _windowService.ShowSettings(new SettingsViewModel(_themeService.UserDefaults, _analyzerDefaults, SaveUserDefaultsAsync));

    private async Task SaveUserDefaultsAsync(UserDefaults defaults)
    {
        ApplyUserDefaults(defaults);

        bool saved = await _themeService.SetUserDefaultsAsync(defaults, CancellationToken.None).ConfigureAwait(true);
        ReportSettingsSaved(saved, "The settings apply to this session, but they could not be saved.");
    }

    /// <summary>Applies saved defaults now: segment size to the next scanned file, the rest to the current views and the benchmark queue.</summary>
    internal void ApplyUserDefaults(UserDefaults defaults)
    {
        ResolvedUserDefaults resolved = defaults.Resolve(_analyzerDefaults);
        BitsTab.SetBitOrder(resolved.MostSignificantBitFirst);
        AnalyzeFile.FixedSegmentSize = resolved.SegmentSize;
        SegmentsTab.MergeThresholdInput = decimal.CreateChecked(resolved.MergeThreshold);

        if (resolved.BucketCount is {} bucketCount)
            DistributionTab.BucketCountInput = bucketCount;
        DistributionTab.UseAutomaticBucketCount = resolved.BucketCount == null;

        RecommendationsTab.SampleCount = resolved.BenchmarkSampleCount;
        RecommendationsTab.TimeoutSeconds = resolved.BenchmarkTimeoutSeconds;
    }

    [RelayCommand]
    private void ShowAbout() => _windowService.ShowAbout(new AboutViewModel());

    [RelayCommand]
    private async Task RemoveRecentFileAsync(RecentFileViewModel? recentFile, CancellationToken token)
    {
        if (recentFile == null)
            return;

        bool saved = await _themeService.RemoveRecentFileAsync(recentFile.FilePath, token).ConfigureAwait(true);
        ReportSettingsSaved(saved, "The recent file was removed for this session, but the list could not be saved.");
    }

    [RelayCommand]
    private void OpenAnalyzeFileDialog() => _windowService.ShowAnalyzeFile(AnalyzeFile);

    [RelayCommand]
    private Task CycleThemeAsync(CancellationToken token) => SetThemeAsync(GetNextTheme(CurrentTheme), token);

    private async Task SetThemeAsync(AppTheme theme, CancellationToken token)
    {
        bool saved = await _themeService.SetThemeAsync(theme, token).ConfigureAwait(true);
        ReportSettingsSaved(saved, "The theme changed for this session, but the preference could not be saved.");
    }

    [RelayCommand]
    private async Task ToggleNavAsync(CancellationToken token)
    {
        IsNavCollapsed = !IsNavCollapsed;

        bool saved = await _themeService.SetNavCollapsedAsync(IsNavCollapsed, token).ConfigureAwait(true);
        ReportSettingsSaved(saved, "The sidebar changed for this session, but the preference could not be saved.");
    }

    /// <summary>Collapses the navigation for narrow windows without changing the saved preference, and restores the preference when the window widens.</summary>
    internal void SetCompactLayout(bool isCompact)
    {
        if (IsCompactLayout == isCompact)
            return;

        IsCompactLayout = isCompact;
        OnPropertyChanged(nameof(IsCompactLayout));
        IsNavCollapsed = isCompact || _themeService.IsNavCollapsed;
    }

    internal async Task ApplyReportAsync(AnalysisResult analysis, FileScanResult source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();

        // Prepare the replacement off-screen. Canceled/failed imports leave the published dataset intact.
        DistributionProjection distribution = await DistributionTab.PrepareAsync(analysis.CreateDistribution, analysis.ValueCategory != AnalyzerValueCategory.String, token).ConfigureAwait(true);
        token.ThrowIfCancellationRequested();
        SegmentDisplayData? segments = await SegmentsTab.PrepareAsync(analysis, token).ConfigureAwait(true);
        token.ThrowIfCancellationRequested();
        if (_disposed)
            return;

        SummaryTab.Apply(analysis.Chart, analysis.Summary);
        DistributionTab.ApplyProjection(distribution);
        SegmentsTab.ApplyProjection(segments);
        if (analysis.Bits != null)
            BitsTab.Apply(analysis.Bits);
        else
            BitsTab.Clear();

        // A full result replacing a sample of the same file keeps the current view.
        bool refinesSample = PublishedAnalysis is { IsSampled: true } previous && string.Equals(previous.FilePath, source.FilePath, StringComparison.OrdinalIgnoreCase);
        PublishedAnalysis = new PublishedAnalysisInfo(source, analysis.Settings, analysis.SampledValueCount);

        UpdateValueCategoryCapabilities();

        if (!refinesSample)
            SelectedTabIndex = 0;

        // Plans and generated code must describe every value, so recommendations wait for the full result.
        if (PublishedAnalysis.IsSampled)
        {
            RecommendationsTab.Clear();
            RecommendationsTab.PlanningMessage = "Recommendations are planned once all values are analyzed.";
        }
        else
            RecommendationsTab.StartPlanning(analysis);

        RecentFileSaveTask = RememberRecentFileAsync(source.FilePath);
    }

    private void SubscribeToChildren()
    {
        AnalyzeFile.PropertyChanged += OnAnalyzeFilePropertyChanged;
        SegmentsTab.PropertyChanged += OnSegmentsPropertyChanged;
        DistributionTab.PropertyChanged += OnDistributionPropertyChanged;
        RecommendationsTab.PropertyChanged += OnRecommendationsPropertyChanged;

        _themeService.PropertyChanged += OnThemeServicePropertyChanged;
    }

    private void OnAnalyzeFilePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AnalyzeFileViewModel.HasPendingAnalysis))
            OnPropertyChanged(nameof(IsShowingPreviousResult));

        if (e.PropertyName is nameof(AnalyzeFileViewModel.Status) or nameof(AnalyzeFileViewModel.AnalysisState) or nameof(AnalyzeFileViewModel.DetailedSummary) or nameof(AnalyzeFileViewModel.LastAnalysisDuration))
            NotifyStatusChanged();

        if (e.PropertyName == nameof(AnalyzeFileViewModel.SegmentSize))
            OnPropertyChanged(nameof(SegmentSizeText));

        if (e.PropertyName == nameof(AnalyzeFileViewModel.CanEditAnalysisSettings))
            UpdateChildEditState();

        if (e.PropertyName == nameof(AnalyzeFileViewModel.EffectiveStorageType))
            UpdateValueCategoryCapabilities();
    }

    private void OnSegmentsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SegmentsTabViewModel.Error))
            NotifyStatusChanged();

        if (e.PropertyName == nameof(SegmentsTabViewModel.MergeThreshold))
            OnPropertyChanged(nameof(MergeThresholdText));

        if (e.PropertyName == nameof(SegmentsTabViewModel.CanMergeSegments))
            OnPropertyChanged(nameof(HasMergeThreshold));
    }

    private void OnRecommendationsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RecommendationsTabViewModel.IsBenchmarking) or nameof(RecommendationsTabViewModel.BenchmarkProgressText) or nameof(RecommendationsTabViewModel.BenchmarkProgress)
            or nameof(RecommendationsTabViewModel.IsPlanning) or nameof(RecommendationsTabViewModel.PlanningProgressText))
            NotifyStatusChanged();

        if (e.PropertyName != nameof(RecommendationsTabViewModel.Recommendations))
            return;

        RecommendationRowViewModel? fastDataDefault = RecommendationsTab.Recommendations.FirstOrDefault(static recommendation => recommendation.IsDefault);
        SummaryTab.DefaultStructure = fastDataDefault == null ? string.Empty : RecommendationRowViewModel.FormatStructure(fastDataDefault.StructureType);
        SummaryTab.DefaultStructureReason = fastDataDefault?.FitReason ?? string.Empty;
    }

    private void OnDistributionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DistributionTabViewModel.Error))
            NotifyStatusChanged();
    }

    private void OnThemeServicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppPreferencesService.CurrentTheme))
        {
            OnPropertyChanged(nameof(CurrentTheme));
            OnPropertyChanged(nameof(IsSystemTheme));
            OnPropertyChanged(nameof(IsLightTheme));
            OnPropertyChanged(nameof(IsDarkTheme));
            OnPropertyChanged(nameof(ThemeButtonText));
        }

        if (e.PropertyName == nameof(AppPreferencesService.RecentFiles))
        {
            OnPropertyChanged(nameof(RecentFiles));
            OnPropertyChanged(nameof(HasRecentFiles));
        }

        if (e.PropertyName == nameof(AppPreferencesService.IsDarkTheme))
        {
            OnPropertyChanged(nameof(IsDarkTheme));
            ApplyChartPalette();
        }
    }

    private async Task RememberRecentFileAsync(string filePath)
    {
        try
        {
            bool saved = await _themeService.AddRecentFileAsync(filePath, CancellationToken.None).ConfigureAwait(true);

            if (!_disposed && !saved)
                ReportSettingsSaved(false, "The file was analyzed, but it could not be added to the saved recent files.");
        }
        catch (ObjectDisposedException) when (_disposed)
        {
            // Application shutdown can dispose the settings service before an outstanding save completes.
        }
    }

    private static AppTheme GetNextTheme(AppTheme theme) => theme switch
    {
        AppTheme.System => AppTheme.Dark,
        AppTheme.Dark => AppTheme.Light,
        AppTheme.Light => AppTheme.System,
        _ => throw new ArgumentOutOfRangeException(nameof(theme), theme, "The theme must be System, Light, or Dark.")
    };

    private void ReportSettingsSaved(bool saved, string failureDetail)
    {
        _settingsError = saved ? null : new FeatureError("Settings not saved", failureDetail);
        NotifyStatusChanged();
    }

    private void NotifyStatusChanged()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(IsStatusOk));
    }

    private void UpdateChildEditState()
    {
        SegmentsTab.CanEditAnalysisSettings = HasAnalysisResult && !AnalyzeFile.IsBusy;
        DistributionTab.CanEditAnalysisSettings = HasAnalysisResult && !AnalyzeFile.IsBusy;
    }

    private void UpdateValueCategoryCapabilities()
    {
        AnalyzerTypeMetadata? metadata = PublishedAnalysis is {} published ? AnalyzerTypeMetadata.Get(published.DataType) : AnalyzeFile.EffectiveTypeMetadata;
        DistributionTab.CanConfigureBuckets = metadata?.SupportsSegments == true;
        SegmentsTab.CanMergeSegments = metadata?.Category == AnalyzerValueCategory.Integer;
        OnPropertyChanged(nameof(IsSegmentsTabVisible));
        OnPropertyChanged(nameof(IsBitsTabVisible));
        UpdateChildEditState();
    }

    private void ApplyChartPalette()
    {
        AnalyzerChartPalette palette = _themeService.IsDarkTheme ? AnalyzerChartPalette.Dark : AnalyzerChartPalette.Light;
        SummaryTab.SetChartPalette(palette);
        SegmentsTab.SetChartPalette(palette);
        DistributionTab.SetChartPalette(palette);
        BitsTab.SetChartPalette(palette);
        RecommendationsTab.SetChartPalette(palette);
    }
}