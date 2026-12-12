using System.ComponentModel.DataAnnotations;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Presentation;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;
using Genbox.FastData.Analyzer.UI.Presentation.Tables;
using Genbox.FastData.Analyzer.UI.Presentation.Validation;
using static Genbox.FastData.Analyzer.UI.Presentation.Charts.AnalyzerChartFactory;

namespace Genbox.FastData.Analyzer.UI.Features.Segments;

internal sealed partial class SegmentsTabViewModel : ValidatingViewModel, IDisposable
{
    private const string MergeThresholdRangeMessage = "Merge threshold must be between 0 and 1.";
    private readonly LatestOperation _refreshOperations = new LatestOperation();
    private readonly SegmentMergeConfig _segmentMergeConfig;
    private readonly TableSort<MergedSegmentViewModel> _sort;
    private SegmentDisplayData? _displayData;
    private bool _disposed;
    private AnalyzerChartPalette _palette = AnalyzerChartPalette.Light;

    public SegmentsTabViewModel() : this(new SegmentMergeConfig()) {}

    internal SegmentsTabViewModel(SegmentMergeConfig segmentMergeConfig)
    {
        ArgumentNullException.ThrowIfNull(segmentMergeConfig);
        _segmentMergeConfig = segmentMergeConfig;
        MergeThreshold = segmentMergeConfig.MergeThreshold;
        MergeThresholdInput = decimal.CreateChecked(segmentMergeConfig.MergeThreshold);
        _sort = new TableSort<MergedSegmentViewModel>(RefreshRowsView);
        RegionSort = _sort.Add("Region", static row => row.Index);
        KeysSort = _sort.Add("Keys", static row => row.KeyCount, SortDirection.Descending);
        AverageFitSort = _sort.Add("Avg. fit", static row => row.AverageConfidenceValue);
        MinimumFitSort = _sort.Add("Min. fit", static row => row.MinimumConfidenceValue);
    }

    internal Task RefreshTask { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    public partial bool CanEditAnalysisSettings { get; set; }

    [ObservableProperty]
    public partial bool CanMergeSegments { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError), nameof(SegmentsUnavailableMessage))]
    public partial FeatureError? Error { get; set; }

    public double MergeThreshold { get; private set; }
    internal SegmentMergeConfig MergeConfig => _segmentMergeConfig with { MergeThreshold = MergeThreshold };

    [ObservableProperty]
    [Required(ErrorMessage = MergeThresholdRangeMessage)]
    [Range(0.0d, 1.0d, ErrorMessage = MergeThresholdRangeMessage)]
    public partial decimal? MergeThresholdInput { get; set; }

    [ObservableProperty]
    public partial MergedSegmentViewModel? SelectedSegment { get; set; }

    public SortColumnViewModel RegionSort { get; }
    public SortColumnViewModel KeysSort { get; }
    public SortColumnViewModel AverageFitSort { get; }
    public SortColumnViewModel MinimumFitSort { get; }

    /// <summary>The table rows, sorted. <see cref="MergedSegmentsView" /> keeps the value order for charts.</summary>
    public IReadOnlyList<MergedSegmentViewModel> SegmentRowsView { get; private set; } = [];

    public string SegmentRowsCount => $"{MergedSegmentsView.Count.ToString(CultureInfo.InvariantCulture)} {(MergedSegmentsView.Count == 1 ? "region" : "regions")}";

    public ChartViewModel SegmentsChart { get; } = new ChartViewModel();
    public IReadOnlyList<MergedSegmentViewModel> MergedSegmentsView => _displayData?.Rows ?? [];
    public IReadOnlyList<SummaryStatViewModel> SegmentSummaryCardsView => _displayData?.Cards ?? [];
    public bool HasSegmentAnalysis => _displayData is { Rows.Length: > 0 };
    public string NavBadge => HasSegmentAnalysis ? MergedSegmentsView.Count.ToString(CultureInfo.InvariantCulture) : string.Empty;
    public string SegmentsUnavailableMessage => HasSegmentAnalysis ? string.Empty : Error?.Detail ?? _displayData?.UnavailableMessage ?? "Analyze a file to view segment results.";
    public bool HasError => Error != null;

    public void Dispose()
    {
        _disposed = true;
        _refreshOperations.Dispose();
        _displayData = null;
    }

    private void RefreshRowsView()
    {
        MergedSegmentViewModel? selected = SelectedSegment;
        SegmentRowsView = _sort.Apply(MergedSegmentsView);
        OnPropertyChanged(nameof(SegmentRowsView));
        OnPropertyChanged(nameof(SegmentRowsCount));
        if (selected != null && SegmentRowsView.Contains(selected))
            SelectedSegment = selected;
        else
            SelectedSegment = SegmentRowsView.FirstOrDefault() ?? selected;
    }

    internal Task<SegmentDisplayData?> PrepareAsync(AnalysisResult analysis, CancellationToken token)
    {
        SegmentMergeConfig config = MergeConfig;
        return Task.Run(() =>
        {
            if (analysis.IntegerSegments != null)
                return SegmentsProjector.PrepareInteger(analysis, config, token);

            return analysis.FloatingPointSegments != null ? SegmentsProjector.PrepareFloatingPoint(analysis, token) : null;
        }, token);
    }

    internal void ApplyProjection(SegmentDisplayData? display)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _refreshOperations.Invalidate();
        ApplyDisplayData(display);
    }

    internal void SetChartPalette(AnalyzerChartPalette palette)
    {
        if (_disposed)
            return;
        _palette = palette;
        ApplyChart();
    }

    partial void OnMergeThresholdInputChanged(decimal? value)
    {
        ValidateIf(CanMergeSegments, value, nameof(MergeThresholdInput));

        if (!IsValidMergeThreshold(value))
            return;
        double threshold = double.CreateChecked(value!.Value);
        if (MergeThresholdInput == decimal.CreateChecked(MergeThreshold))
            return;
        MergeThreshold = threshold;
        OnPropertyChanged(nameof(MergeThreshold));
        if (CanMergeSegments && _displayData?.Analysis.IntegerSegments is { Segments.Count: > 0 })
            QueueMergedSegmentRefresh();
    }

    partial void OnCanMergeSegmentsChanged(bool value) => ValidateIf(value, MergeThresholdInput, nameof(MergeThresholdInput));

    private static bool IsValidMergeThreshold(decimal? value) => value is >= 0m and <= 1m;

    private void QueueMergedSegmentRefresh()
    {
        if (_disposed || _displayData?.Analysis is not { IntegerSegments: not null } analysis)
            return;
        CancellationTokenSource operation = _refreshOperations.Begin(CancellationToken.None);
        RefreshTask = RefreshMergedSegmentsAsync(analysis, operation);
    }

    private async Task RefreshMergedSegmentsAsync(AnalysisResult analysis, CancellationTokenSource operation)
    {
        try
        {
            SegmentDisplayData display = (await PrepareAsync(analysis, operation.Token).ConfigureAwait(true))!;
            operation.Token.ThrowIfCancellationRequested();
            if (!_refreshOperations.IsCurrent(operation))
                return;

            // A failed refresh leaves the last usable chart and rows visible.
            if (display.Error == null)
                ApplyDisplayData(display);
            else
                Error = display.Error;
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            // A newer refresh or disposal canceled this one.
        }
        finally { _refreshOperations.Complete(operation); }
    }

    private void ApplyDisplayData(SegmentDisplayData? display)
    {
        _displayData = display;
        Error = display?.Error;
        SelectedSegment = display?.Rows.FirstOrDefault();
        OnPropertyChanged(nameof(NavBadge));
        OnPropertyChanged(nameof(MergedSegmentsView));
        RefreshRowsView();
        OnPropertyChanged(nameof(SegmentSummaryCardsView));
        OnPropertyChanged(nameof(HasSegmentAnalysis));
        OnPropertyChanged(nameof(SegmentsUnavailableMessage));
        ApplyChart();
    }

    private void ApplyChart()
    {
        if (_displayData is not {} display || !HasSegmentAnalysis)
        {
            SegmentsChart.Clear();
            return;
        }

        ChartData chart = display.Chart;
        if (display.Analysis.FloatingPointSegments is {} floating)
            SegmentsChart.Update(CreateFloatingPointSegments(chart, floating.Segments, _palette));
        else if (display.Analysis.IntegerSegments is {} integer && display.MergedSegments is {} merged)
            SegmentsChart.Update(CreateSegments(chart, merged, integer.Segments, _palette));
    }
}