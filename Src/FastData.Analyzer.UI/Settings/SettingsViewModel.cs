using System.ComponentModel.DataAnnotations;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Analyzer.UI.Features.Distribution;
using Genbox.FastData.Analyzer.UI.Presentation;
using Genbox.FastData.Analyzer.UI.Presentation.Validation;

namespace Genbox.FastData.Analyzer.UI.Settings;

/// <summary>Edits the analysis, display and benchmark defaults. Values are only applied when saved.</summary>
internal sealed partial class SettingsViewModel : DialogViewModel
{
    private const string MergeThresholdMessage = "Merge threshold must be between 0 and 1.";
    private readonly AnalyzerDefaults _defaults;
    private readonly Func<UserDefaults, Task> _save;

    internal SettingsViewModel(UserDefaults current, AnalyzerDefaults defaults, Func<UserDefaults, Task> save)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentNullException.ThrowIfNull(save);
        _defaults = defaults;
        _save = save;
        ErrorsChanged += (_, _) => SaveCommand.NotifyCanExecuteChanged();
        Load(current);
    }

    [ObservableProperty]
    [WholeNumberRange(1, DistributionBucketCountSelector.MaxDistributionBucketCount, "Histogram bucket count")]
    public partial decimal? BucketCountInput { get; set; }

    [ObservableProperty]
    [Required(ErrorMessage = MergeThresholdMessage)]
    [Range(0.0d, 1.0d, ErrorMessage = MergeThresholdMessage)]
    public partial decimal? MergeThresholdInput { get; set; }

    [ObservableProperty]
    [WholeNumberRange(1, AnalyzerDefaults.MaximumBenchmarkSampleCount, "Samples per benchmark")]
    public partial decimal? SampleCountInput { get; set; }

    [ObservableProperty]
    [WholeNumberRange(SegmentAnalysisConfig.MinimumSegmentSize, SegmentPlanner.MaximumSegmentSize, "Segment size")]
    public partial decimal? SegmentSizeInput { get; set; }

    [ObservableProperty]
    public partial int SelectedBitOrderIndex { get; set; }

    [ObservableProperty]
    [WholeNumberRange(1, AnalyzerDefaults.MaximumBenchmarkTimeoutSeconds, "Benchmark timeout in seconds")]
    public partial decimal? TimeoutSecondsInput { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditBucketCount))]
    public partial bool UseAutomaticBucketCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditSegmentSize))]
    public partial bool UseRecommendedSegmentSize { get; set; }

    public static decimal MinimumSegmentSize => SegmentAnalysisConfig.MinimumSegmentSize;
    public static decimal MaximumSegmentSize => SegmentPlanner.MaximumSegmentSize;
    public static decimal MaximumBucketCount => DistributionBucketCountSelector.MaxDistributionBucketCount;
    public static decimal MaximumSampleCount => AnalyzerDefaults.MaximumBenchmarkSampleCount;
    public static decimal MaximumTimeoutSeconds => AnalyzerDefaults.MaximumBenchmarkTimeoutSeconds;
    public bool CanEditSegmentSize => !UseRecommendedSegmentSize;
    public bool CanEditBucketCount => !UseAutomaticBucketCount;

    [RelayCommand]
    private void RestoreDefaults() => Load(new UserDefaults());

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        await _save(CreateDefaults()).ConfigureAwait(true);
        RequestClose();
    }

    private bool CanSave() => !HasErrors;

    partial void OnBucketCountInputChanged(decimal? value) => ValidateIf(!UseAutomaticBucketCount, value, nameof(BucketCountInput));
    partial void OnUseAutomaticBucketCountChanged(bool value) => ValidateIf(!value, BucketCountInput, nameof(BucketCountInput));
    partial void OnSegmentSizeInputChanged(decimal? value) => ValidateIf(!UseRecommendedSegmentSize, value, nameof(SegmentSizeInput));
    partial void OnUseRecommendedSegmentSizeChanged(bool value) => ValidateIf(!value, SegmentSizeInput, nameof(SegmentSizeInput));
    partial void OnMergeThresholdInputChanged(decimal? value) => ValidateProperty(value, nameof(MergeThresholdInput));
    partial void OnSampleCountInputChanged(decimal? value) => ValidateProperty(value, nameof(SampleCountInput));
    partial void OnTimeoutSecondsInputChanged(decimal? value) => ValidateProperty(value, nameof(TimeoutSecondsInput));

    /// <summary>Only values that differ from the application defaults are stored, so later default changes still apply.</summary>
    internal UserDefaults CreateDefaults()
    {
        decimal mergeThreshold = MergeThresholdInput!.Value;
        int sampleCount = decimal.ToInt32(SampleCountInput!.Value);
        int timeoutSeconds = decimal.ToInt32(TimeoutSecondsInput!.Value);
        return new UserDefaults
        {
            SegmentSize = UseRecommendedSegmentSize ? null : decimal.ToInt32(SegmentSizeInput!.Value),
            MergeThreshold = mergeThreshold == decimal.CreateChecked(_defaults.MergeThreshold) ? null : double.CreateChecked(mergeThreshold),
            BucketCount = UseAutomaticBucketCount ? null : decimal.ToInt32(BucketCountInput!.Value),
            MostSignificantBitFirst = SelectedBitOrderIndex == 0 ? null : false,
            BenchmarkSampleCount = sampleCount == _defaults.BenchmarkSampleCount ? null : sampleCount,
            BenchmarkTimeoutSeconds = timeoutSeconds == _defaults.BenchmarkTimeoutSeconds ? null : timeoutSeconds
        };
    }

    private void Load(UserDefaults overrides)
    {
        ResolvedUserDefaults values = overrides.Resolve(_defaults);
        SelectedBitOrderIndex = values.MostSignificantBitFirst ? 0 : 1;
        UseRecommendedSegmentSize = values.SegmentSize == null;
        SegmentSizeInput = values.SegmentSize ?? _defaults.SegmentSize;
        MergeThresholdInput = decimal.CreateChecked(values.MergeThreshold);
        UseAutomaticBucketCount = values.BucketCount == null;
        BucketCountInput = values.BucketCount ?? _defaults.BucketCount;
        SampleCountInput = values.BenchmarkSampleCount;
        TimeoutSecondsInput = values.BenchmarkTimeoutSeconds;
    }
}