using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Genbox.FastData.Analyzer.UI.Presentation;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Analyzer.UI.Presentation.Validation;
using Genbox.FastData.Analyzer.UI.Settings;
using static Genbox.FastData.Analyzer.UI.Presentation.Charts.AnalyzerChartFactory;

namespace Genbox.FastData.Analyzer.UI.Features.Distribution;

internal sealed partial class DistributionTabViewModel : ValidatingViewModel, IDisposable
{
    private readonly int _refreshDebounceMilliseconds;
    private readonly LatestOperation _refreshOperations = new LatestOperation();

    private volatile bool _disposed;

    private Func<DistributionDisplayOptions, DistributionDisplayData>? _distributionSource;
    private AnalyzerChartPalette _palette = AnalyzerChartPalette.Light;

    public DistributionTabViewModel()
        : this(new AnalyzerUiOptions()) {}

    internal DistributionTabViewModel(AnalyzerUiOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        BucketCount = options.DefaultDistributionBucketCount;
        BucketCountInput = options.DefaultDistributionBucketCount;
        _refreshDebounceMilliseconds = options.DistributionRefreshDebounceMilliseconds;
    }

    internal Task RefreshTask { get; private set; } = Task.CompletedTask;
    public int BucketCount { get; private set; }

    [ObservableProperty]
    [WholeNumberRange(1, DistributionBucketCountSelector.MaxDistributionBucketCount, "Bucket count")]
    public partial decimal? BucketCountInput { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditBucketCount))]
    public partial bool CanConfigureBuckets { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditBucketCount))]
    public partial bool CanEditAnalysisSettings { get; set; }

    [ObservableProperty]
    public partial DistributionDisplayData Display { get; set; } = new DistributionDisplayData([], [], new DistributionBucketCountSelection(null, 0));

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial FeatureError? Error { get; set; }

    [ObservableProperty]
    public partial bool IsRefreshingDistribution { get; set; }

    [ObservableProperty]
    public partial ValueDistributionBucketViewModel? SelectedBucket { get; set; }

    [ObservableProperty]
    public partial bool UseAutomaticBucketCount { get; set; } = true;

    [ObservableProperty]
    public partial bool UseDistributionLogScale { get; set; }

    [ObservableProperty]
    public partial bool UseDistributionPercent { get; set; }

    public ChartViewModel DistributionChart { get; } = new ChartViewModel();
    public bool HasError => Error != null;
    public static decimal MaxDistributionBucketCount => DistributionBucketCountSelector.MaxDistributionBucketCount;
    public bool CanEditBucketCount => CanEditAnalysisSettings && CanConfigureBuckets && !UseAutomaticBucketCount;
    public int ValueModeIndex { get => UseDistributionPercent ? 1 : 0; set => UseDistributionPercent = value == 1; }
    public int ScaleModeIndex { get => UseDistributionLogScale ? 1 : 0; set => UseDistributionLogScale = value == 1; }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _refreshOperations.Dispose();
        IsRefreshingDistribution = false;
        _distributionSource = null;
        Display = new DistributionDisplayData([], [], new DistributionBucketCountSelection(null, 0));
    }

    internal Task<DistributionProjection> PrepareAsync(Func<DistributionDisplayOptions, DistributionDisplayData> source, bool configureBuckets, CancellationToken token) => PrepareDisplayAsync(source, CreateDisplayOptions(configureBuckets, token));

    internal void ApplyProjection(DistributionProjection projection)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _refreshOperations.Invalidate();
        IsRefreshingDistribution = false;
        _distributionSource = projection.Source;
        ApplyDisplayData(projection.Display, projection.Error);
    }

    private static async Task<DistributionProjection> PrepareDisplayAsync(Func<DistributionDisplayOptions, DistributionDisplayData> source, DistributionDisplayOptions options)
    {
        try
        {
            DistributionDisplayData display = await Task.Run(() => source(options), options.Token).ConfigureAwait(false);
            options.Token.ThrowIfCancellationRequested();
            return new DistributionProjection(source, display, null);
        }
        catch (OperationCanceledException) when (options.Token.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            return new DistributionProjection(source, null, new FeatureError("Distribution failed", ex.Message));
        }
    }

    internal void SetChartPalette(AnalyzerChartPalette palette)
    {
        if (_disposed)
            return;

        _palette = palette;
        ApplyRendering();
    }

    partial void OnBucketCountInputChanged(decimal? value)
    {
        ValidateBucketCount();

        if (!AnalyzerInputValidation.TryValidateWholeNumber(value, 1, DistributionBucketCountSelector.MaxDistributionBucketCount, "Bucket count", out int bucketCount, out _))
            return;
        if (BucketCount == bucketCount)
            return;
        BucketCount = bucketCount;
        OnPropertyChanged(nameof(BucketCount));
        if (!UseAutomaticBucketCount)
            QueueRefresh();
    }

    partial void OnUseAutomaticBucketCountChanged(bool value)
    {
        OnPropertyChanged(nameof(CanEditBucketCount));
        ValidateBucketCount();

        QueueRefresh();
    }

    partial void OnCanConfigureBucketsChanged(bool value) => ValidateBucketCount();

    // A bucket count only applies when buckets are configurable and not picked automatically.
    private void ValidateBucketCount() => ValidateIf(CanConfigureBuckets && !UseAutomaticBucketCount, BucketCountInput, nameof(BucketCountInput));

    partial void OnUseDistributionPercentChanged(bool value)
    {
        OnPropertyChanged(nameof(ValueModeIndex));
        ApplyRendering();
    }

    partial void OnUseDistributionLogScaleChanged(bool value)
    {
        OnPropertyChanged(nameof(ScaleModeIndex));
        ApplyRendering();
    }

    private DistributionDisplayOptions CreateDisplayOptions(bool configureBuckets, CancellationToken token) => new DistributionDisplayOptions(configureBuckets && !UseAutomaticBucketCount ? BucketCount : null, token);

    private void QueueRefresh()
    {
        if (_disposed || _distributionSource is not {} source || HasErrors)
            return;

        CancellationTokenSource operation = _refreshOperations.Begin(CancellationToken.None);
        IsRefreshingDistribution = true;
        RefreshTask = RefreshDistributionViewAsync(source, operation);
    }

    private async Task RefreshDistributionViewAsync(Func<DistributionDisplayOptions, DistributionDisplayData> source, CancellationTokenSource operation)
    {
        CancellationToken token = operation.Token;

        try
        {
            DistributionDisplayOptions displayOptions = CreateDisplayOptions(CanConfigureBuckets, token);
            await Task.Delay(_refreshDebounceMilliseconds, token).ConfigureAwait(true);
            DistributionProjection projection = await PrepareDisplayAsync(source, displayOptions).ConfigureAwait(true);

            token.ThrowIfCancellationRequested();
            if (!_refreshOperations.IsCurrent(operation))
                return;

            if (projection.Display is {} display)
                ApplyDisplayData(display, projection.Error);
            else
                Error = projection.Error;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A newer refresh or disposal canceled this one.
        }
        finally
        {
            if (_refreshOperations.Complete(operation))
                IsRefreshingDistribution = false;
        }
    }

    private void ApplyDisplayData(DistributionDisplayData? displayData, FeatureError? error = null)
    {
        Display = displayData ?? new DistributionDisplayData([], [], new DistributionBucketCountSelection(null, 0));
        Error = error;

        if (UseAutomaticBucketCount && displayData is { BucketCountSelection.EffectiveBucketCount: > 0 })
            BucketCountInput = displayData.BucketCountSelection.EffectiveBucketCount;

        SelectedBucket = displayData?.Buckets.Count > 0 ? displayData.Buckets.MaxBy(static bucket => bucket.CountValue) : null;
        ApplyRendering();
    }

    [RelayCommand]
    private void SelectBucket(int index)
    {
        if (Display is {} display && index >= 0 && index < display.Buckets.Count)
            SelectedBucket = display.Buckets[index];
    }

    private void ApplyRendering()
    {
        if (_disposed)
            return;

        DistributionChart.Update(CreateDistribution(Display.Buckets, UseDistributionPercent, UseDistributionLogScale, _palette));
    }
}