using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Genbox.FastData.Library.Benchmarking;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Analyzer.UI.Presentation;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Analyzer.UI.Presentation.Tables;
using Genbox.FastData.Enums;

namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

internal sealed partial class RecommendationsTabViewModel : ObservableObject, IDisposable
{
    private static readonly RecommendationWorkloadOption[] _workloadOptions =
    [
        new RecommendationWorkloadOption("Existing", "Queries every unique imported key once in shuffled order; all queries are hits.") { Kind = BenchmarkWorkloadKind.Existing },
        new RecommendationWorkloadOption("Missing", "Queries proven-absent values. Integer misses split evenly between interior and exterior gaps when possible. Floating-point and string misses favor observed ranges, lengths and characters.") { Kind = BenchmarkWorkloadKind.Missing },
        new RecommendationWorkloadOption("Mixed", $"Uses {BenchmarkLimits.DefaultQueryCount.ToInvariant("N0")} deterministic queries split 50/50 between existing and proven-missing values.") { Kind = BenchmarkWorkloadKind.Mixed },
        new RecommendationWorkloadOption("Random", $"Uses {BenchmarkLimits.DefaultQueryCount.ToInvariant("N0")} deterministic values from the observed numeric range or observed string lengths and character set; the natural hit ratio is reported.") { Kind = BenchmarkWorkloadKind.Random }
    ];

    private readonly Dictionary<BenchmarkCacheKey, RecommendationMeasurementDetails> _benchmarkCache = new Dictionary<BenchmarkCacheKey, RecommendationMeasurementDetails>();
    private readonly LatestOperation _benchmarkOperations = new LatestOperation();
    private readonly IBenchmarkService _benchmarkService;
    private readonly RecommendationPlanner _planner;
    private readonly LatestOperation _planningOperations = new LatestOperation();

    private readonly List<RecommendationRowViewModel> _rows = new List<RecommendationRowViewModel>();

    private readonly TableSort<RecommendationRowViewModel> _sort;
    private BenchmarkDataset? _dataset;
    private bool _disposed;
    private AnalyzerChartPalette _palette = AnalyzerChartPalette.Light;

    private RecommendationRowViewModel[] _tradeoffRows = [];

    internal RecommendationsTabViewModel(IBenchmarkService benchmarkService)
    {
        _benchmarkService = benchmarkService;
        _planner = new RecommendationPlanner(benchmarkService);
        _sort = new TableSort<RecommendationRowViewModel>(RefreshView);
        StructureSort = _sort.Add("Structure", static row => row.StructureName);
        SizeSort = _sort.Add("Logical data", static row => row.IsSupported ? row.Plan.MemoryUsage?.EstimatedDataBytes : null);
        TimeSort = _sort.Add("Time / query", static row => row.CorrectedNanosecondsPerQuery);
        EfficiencySort = _sort.Add("Efficiency", static row => row.Efficiency, SortDirection.Descending);
        EfficiencySort.Direction = SortDirection.Descending;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BenchmarkProgressText), nameof(BenchmarkProgress))]
    public partial int BenchmarkCompleted { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BenchmarkProgressText))]
    public partial string BenchmarkCurrentName { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBenchmarkProgress), nameof(BenchmarkProgressText), nameof(BenchmarkProgress))]
    public partial int BenchmarkTotal { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanBenchmarkAll))]
    [NotifyCanExecuteChangedFor(nameof(BenchmarkAllCommand), nameof(CancelBenchmarkCommand), nameof(RunBenchmarkCommand))]
    public partial bool IsBenchmarking { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlanningProgressText), nameof(CanBenchmarkAll))]
    [NotifyCanExecuteChangedFor(nameof(BenchmarkAllCommand))]
    public partial bool IsPlanning { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlanningProgressText), nameof(PlanningProgress))]
    public partial int PlanningCompleted { get; set; }

    [ObservableProperty]
    public partial string PlanningMessage { get; set; } = "Analyze a dataset to compare generated lookup structures.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlanningProgressText), nameof(PlanningProgress))]
    public partial int PlanningTotal { get; set; }

    public IReadOnlyList<RecommendationRowViewModel> Recommendations { get; private set; } = [];
    public IReadOnlyList<RecommendationRowViewModel> UnavailableRecommendations { get; private set; } = [];

    [ObservableProperty]
    public partial int SampleCount { get; set; } = BenchmarkRunSettings.DefaultSampleCount;

    [ObservableProperty]
    public partial RecommendationRowViewModel? SelectedRecommendation { get; set; }

    [ObservableProperty]
    public partial RecommendationWorkloadOption SelectedWorkload { get; set; } = _workloadOptions[2];

    /// <summary>The time axis of the memory-vs-speed chart uses a log scale (the default) or a linear one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TradeoffScaleIndex))]
    public partial bool UseTradeoffLogScale { get; set; } = true;

    public SortColumnViewModel StructureSort { get; }
    public SortColumnViewModel SizeSort { get; }
    public SortColumnViewModel TimeSort { get; }
    public SortColumnViewModel EfficiencySort { get; }

    /// <summary>The table rows: <see cref="Recommendations" /> sorted by the active column, then the unavailable candidates.</summary>
    public IReadOnlyList<RecommendationRowViewModel> RecommendationsView { get; private set; } = [];

    public static IReadOnlyList<RecommendationWorkloadOption> WorkloadOptions => _workloadOptions;
    public ChartViewModel TradeoffChart { get; } = new ChartViewModel();
    public int TradeoffScaleIndex { get => UseTradeoffLogScale ? 1 : 0; set => UseTradeoffLogScale = value == 1; }

    /// <summary>The per-request benchmark limit chosen in Settings.</summary>
    internal int TimeoutSeconds { get; set; } = BenchmarkRunSettings.DefaultTimeoutSeconds;

    /// <summary>Fraction of the candidate plans requested so far, or null before the candidate count is known.</summary>
    public double? PlanningProgress => PlanningTotal > 0 ? (double)PlanningCompleted / PlanningTotal : null;

    /// <summary>The status bar message while recommendations are planned.</summary>
    public string PlanningProgressText => PlanningTotal > 0
        ? $"Planning recommendations · {PlanningCompleted.ToInvariant("D")} of {PlanningTotal.ToInvariant("D")} candidates"
        : "Planning recommendations";

    /// <summary>True while Benchmark all measures more than one structure, so progress can be counted.</summary>
    public bool HasBenchmarkProgress => BenchmarkTotal > 1;

    /// <summary>Fraction of the structures Benchmark all has measured.</summary>
    public double BenchmarkProgress => BenchmarkTotal > 0 ? (double)BenchmarkCompleted / BenchmarkTotal : 0.0d;

    private string BenchmarkCountText => $"{BenchmarkCompleted.ToInvariant("D")} of {BenchmarkTotal.ToInvariant("D")}";

    /// <summary>The status bar message while benchmarking.</summary>
    public string BenchmarkProgressText
    {
        get
        {
            if (!HasBenchmarkProgress)
                return $"Benchmarking {BenchmarkCurrentName}";
            if (BenchmarkCompleted >= BenchmarkTotal)
                return $"{BenchmarkCountText} measured";
            return $"Benchmarking {BenchmarkCurrentName} · {BenchmarkCountText} measured";
        }
    }

    public bool HasTradeoffData => _tradeoffRows.Length > 0;
    public string NavBadge => RecommendationsView.Count == 0 ? string.Empty : RecommendationsView.Count.ToInvariant("D");
    public bool HasRecommendations => RecommendationsView.Count > 0;
    public bool CanBenchmarkAll => !IsPlanning && !IsBenchmarking && Recommendations.Count > 0;

    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "Exposes the planning task this view model started so tests can await its completion.")]
    internal Task PlanningTask { get; private set; } = Task.CompletedTask;

    /// <summary>Invoked with a code view model when the user asks to see generated source.</summary>
    internal Action<GeneratedCodeViewModel>? ShowGeneratedCodeRequested { get; set; }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _planningOperations.Dispose();
        _benchmarkOperations.Dispose();
        ResetState();
    }

    private void ResetState()
    {
        _dataset = null;
        _benchmarkCache.Clear();
        IsPlanning = false;
        IsBenchmarking = false;
        BenchmarkTotal = 0;
    }

    private void RefreshView()
    {
        RecommendationRowViewModel? selected = SelectedRecommendation;
        RecommendationsView = _sort.Apply(Recommendations).Concat(_sort.Apply(UnavailableRecommendations)).ToArray();
        OnPropertyChanged(nameof(RecommendationsView));
        OnPropertyChanged(nameof(HasRecommendations));
        OnPropertyChanged(nameof(NavBadge));

        // Replacing the list clears the list box selection; keep the detail panel on the same row when it is still shown.
        SelectedRecommendation = selected != null && RecommendationsView.Any(row => ReferenceEquals(row, selected)) ? selected : RecommendationsView.FirstOrDefault() ?? selected;
    }

    [SuppressMessage("Correctness", "IDISP001:Dispose created", Justification = "LatestOperation.Complete disposes the request's token source after its work finishes.")]
    internal async Task ApplyAsync(AnalysisResult analysis, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        token.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_disposed, this);

        CancellationTokenSource operation = _planningOperations.Begin(token);
        _benchmarkOperations.Invalidate();
        _dataset = new BenchmarkDataset(analysis.DataType, analysis.Dataset.UniqueValues);
        _benchmarkCache.Clear();
        PlanningCompleted = 0;
        PlanningTotal = 0;
        IsPlanning = true;
        IsBenchmarking = false;
        BenchmarkTotal = 0;

        ClearPublishedRecommendations("Planning automatic selection and compatible candidates...");

        try
        {
            await _planner.PlanAsync(analysis, _dataset, (candidate, completed, total) =>
            {
                if (!_planningOperations.IsCurrent(operation))
                    return;
                if (candidate != null)
                    _rows.Add(CreateRecommendation(candidate));
                PlanningTotal = total;
                PlanningCompleted = completed;
                PublishRows();
            }, operation.Token).ConfigureAwait(true);

            if (!_planningOperations.IsCurrent(operation))
                return;

            UpdateRankings();
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            token.ThrowIfCancellationRequested();

            // Canceled from the status bar: keep and rank what was planned so far.
            if (_planningOperations.IsCurrent(operation))
            {
                PlanningMessage = "Planning canceled; showing the candidates planned so far.";
                UpdateRankings();
            }
        }
        catch (Exception exception)
        {
            if (_planningOperations.IsCurrent(operation))
            {
                _rows.Add(RecommendationRowViewModel.Unavailable("Recommendations", exception.Message));
                PublishRows();
                PlanningMessage = $"Recommendations unavailable: {exception.Message}";
            }
        }
        finally
        {
            if (_planningOperations.Complete(operation))
                IsPlanning = false;
        }
    }

    private void PublishRows()
    {
        _rows.Sort(static (left, right) =>
        {
            int result = left.Tier.CompareTo(right.Tier);
            if (result == 0) result = (right.Plan.MemoryUsage?.IsComplete() == true).CompareTo(left.Plan.MemoryUsage?.IsComplete() == true);
            if (result == 0) result = left.GeneratedBytes.CompareTo(right.GeneratedBytes);
            return result != 0 ? result : left.StructureType.CompareTo(right.StructureType);
        });
        Recommendations = _rows.Where(static row => row.IsSupported).ToArray();
        UnavailableRecommendations = _rows.Where(static row => !row.IsSupported).ToArray();
        OnPropertyChanged(nameof(Recommendations));
        OnPropertyChanged(nameof(UnavailableRecommendations));
        OnPropertyChanged(nameof(CanBenchmarkAll));
        BenchmarkAllCommand.NotifyCanExecuteChanged();
        RefreshView();
        int approximate = _rows.Count(static row => row.IsSupported && row.IsApproximate);
        int unavailable = _rows.Count(static row => !row.IsSupported);
        PlanningMessage = $"Planned {(_rows.Count - approximate - unavailable).ToInvariant("N0")} exact candidates"
                          + (approximate > 0 ? $" and {approximate.ToInvariant("N0")} approximate option" : string.Empty)
                          + (unavailable > 0 ? $"; {unavailable.ToInvariant("N0")} unavailable" : string.Empty) + ".";
    }

    internal void StartPlanning(AnalysisResult analysis) => PlanningTask = ApplyAsync(analysis, CancellationToken.None);

    /// <summary>Stops planning further candidates; the ones already planned stay listed.</summary>
    internal void CancelPlanning()
    {
        if (IsPlanning)
            _planningOperations.Cancel();
    }

    internal void Clear()
    {
        if (_disposed)
            return;

        _planningOperations.Invalidate();
        _benchmarkOperations.Invalidate();
        ResetState();
        ClearPublishedRecommendations("Analyze a dataset to compare generated lookup structures.");
    }

    internal Task BenchmarkRecommendationAsync(RecommendationRowViewModel recommendation, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(recommendation);
        return BenchmarkRowsAsync([recommendation], token);
    }

    [RelayCommand(CanExecute = nameof(CanRunBenchmark))]
    private Task RunBenchmarkAsync(RecommendationRowViewModel? recommendation, CancellationToken token) => recommendation == null ? Task.CompletedTask : BenchmarkRecommendationAsync(recommendation, token);

    private bool CanRunBenchmark(RecommendationRowViewModel? recommendation) => recommendation is { IsSupported: true } && !IsBenchmarking;

    private static bool CanViewGeneratedCode(RecommendationRowViewModel? recommendation) => recommendation is { IsSupported: true };

    [RelayCommand(CanExecute = nameof(CanViewGeneratedCode))]
    [SuppressMessage("Correctness", "IDISP001:Dispose created", Justification = "The window owns the view model once it is shown, and disposes it when it closes.")]
    private void ViewGeneratedCode(RecommendationRowViewModel? recommendation)
    {
        if (recommendation is not { IsSupported: true } || _dataset is not {} dataset || ShowGeneratedCodeRequested is not {} show)
            return;

        StructureType requested = recommendation.RequestedStructure;
        GeneratedCodeViewModel code = new GeneratedCodeViewModel(requested, LoadAsync);

        try
        {
            show(code);
        }
        catch
        {
            code.Dispose();
            throw;
        }

        async Task<GeneratedFastDataSource> LoadAsync(GeneratedLanguage language, CancellationToken token)
        {
            GeneratedFastDataSource generated = await _benchmarkService.GetSourceAsync(dataset, requested, language, token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();

            // The recommendation and its measurements describe C#. Other targets can select different layouts.
            if (language == GeneratedLanguage.CSharp && ReferenceEquals(dataset, _dataset) && !ReferenceEquals(generated.Plan, recommendation.Plan))
                ApplyGeneration(recommendation, generated.Plan, recommendation.MeasurementDetails);

            return generated;
        }
    }

    [RelayCommand(CanExecute = nameof(CanBenchmarkAll))]
    private Task BenchmarkAllAsync(CancellationToken token) => CanBenchmarkAll ? BenchmarkRowsAsync(Recommendations, token) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(IsBenchmarking))]
    private void CancelBenchmark() => _benchmarkOperations.Cancel();

    partial void OnSampleCountChanged(int value) => RestoreBenchmarkResults();

    partial void OnSelectedWorkloadChanged(RecommendationWorkloadOption value) => RestoreBenchmarkResults();

    private void RestoreBenchmarkResults()
    {
        if (IsBenchmarking)
            CancelBenchmark();

        foreach (RecommendationRowViewModel recommendation in Recommendations)
        {
            BenchmarkCacheKey key = new BenchmarkCacheKey(recommendation.RequestedStructure, SelectedWorkload.Kind, SampleCount);
            recommendation.ApplyState(recommendation.Plan, _benchmarkCache.GetValueOrDefault(key, RecommendationMeasurementDetails.Empty));
        }

        UpdateRankings();
    }

    internal void SetChartPalette(AnalyzerChartPalette palette)
    {
        _palette = palette;
        UpdateTradeoffChart(_tradeoffRows);
    }

    private RecommendationRowViewModel CreateRecommendation(PlannedRecommendation recommendation) =>
        new RecommendationRowViewModel(recommendation.Plan, recommendation.StructureType, recommendation.Tier, recommendation.Reason, recommendation.IsDefault, recommendation.FitReason)
        {
            RunBenchmarkCommand = RunBenchmarkCommand,
            ViewGeneratedCodeCommand = ViewGeneratedCodeCommand,
            AvailabilityChanged = OnAvailabilityChanged
        };

    private void OnAvailabilityChanged()
    {
        PublishRows();
        RunBenchmarkCommand.NotifyCanExecuteChanged();
        ViewGeneratedCodeCommand.NotifyCanExecuteChanged();
    }

    [SuppressMessage("Correctness", "IDISP001:Dispose created", Justification = "LatestOperation.Complete disposes the request's token source after its work finishes.")]
    private async Task BenchmarkRowsAsync(IReadOnlyList<RecommendationRowViewModel> rows, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_dataset is not {} dataset || IsBenchmarking)
            return;

        BenchmarkWorkloadSpec workload = new BenchmarkWorkloadSpec(SelectedWorkload.Kind);
        BenchmarkRunSettings settings = new BenchmarkRunSettings(SampleCount: SampleCount, TimeoutSeconds: TimeoutSeconds);
        CancellationTokenSource operation = _benchmarkOperations.Begin(token);
        IsBenchmarking = true;
        BenchmarkCompleted = 0;
        BenchmarkTotal = rows.Count(static row => row.IsSupported);

        try
        {
            foreach (RecommendationRowViewModel recommendation in rows)
            {
                operation.Token.ThrowIfCancellationRequested();
                if (!recommendation.IsSupported)
                    continue;
                BenchmarkCurrentName = recommendation.StructureName;
                await BenchmarkRowAsync(recommendation, dataset, workload, settings, operation).ConfigureAwait(true);
                BenchmarkCompleted++;
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            token.ThrowIfCancellationRequested();
        }
        finally
        {
            if (_benchmarkOperations.Complete(operation))
            {
                IsBenchmarking = false;
                BenchmarkTotal = 0;
            }
        }
    }

    private async Task BenchmarkRowAsync(RecommendationRowViewModel recommendation, BenchmarkDataset dataset, BenchmarkWorkloadSpec workload, BenchmarkRunSettings settings, CancellationTokenSource operation)
    {
        if (!_benchmarkOperations.IsCurrent(operation))
            return;

        CancellationToken token = operation.Token;
        recommendation.IsBenchmarking = true;
        RecommendationMeasurementDetails measurement;
        bool timedOut = false;

        try
        {
            BenchmarkResult result = await _benchmarkService.BenchmarkAsync(dataset, recommendation.RequestedStructure, workload, settings, token).ConfigureAwait(true);
            measurement = new RecommendationMeasurementDetails(result, null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !token.IsCancellationRequested)
        {
            // A timeout depends on the configured limit, which is not part of the cache key.
            timedOut = exception is TimeoutException;
            measurement = new RecommendationMeasurementDetails(null, exception.Message);
        }
        finally
        {
            recommendation.IsBenchmarking = false;
        }

        token.ThrowIfCancellationRequested();
        if (!_benchmarkOperations.IsCurrent(operation))
            return;

        BenchmarkPlanResult plan = measurement.Result?.Plan ?? recommendation.Plan;
        if (plan.IsApplicable && !timedOut)
            _benchmarkCache[new BenchmarkCacheKey(recommendation.RequestedStructure, workload.Kind, settings.SampleCount)] = measurement;
        ApplyGeneration(recommendation, plan, measurement);
    }

    private void ApplyGeneration(RecommendationRowViewModel recommendation, BenchmarkPlanResult plan, RecommendationMeasurementDetails measurement)
    {
        recommendation.ApplyState(plan, plan.IsApplicable ? measurement : RecommendationMeasurementDetails.Empty);
        UpdateRankings();
    }

    private void UpdateRankings()
    {
        RecommendationRanking[] rankings = RecommendationComparison.Calculate(Recommendations.Select(static row => new RecommendationMetrics(row.IsApproximate, row.HasCompleteMemory, row.GeneratedBytes, row.CorrectedNanosecondsPerQuery)).ToArray());

        for (int i = 0; i < Recommendations.Count; i++)
            Recommendations[i].ApplyRanking(rankings[i]);

        UpdateTradeoffChart(Recommendations.Where(static row => !row.IsApproximate && row.HasCompleteMemory && row.CorrectedNanosecondsPerQuery.HasValue).ToArray());

        if (_sort.Active != null)
            RefreshView();
    }

    partial void OnUseTradeoffLogScaleChanged(bool value) => UpdateTradeoffChart(_tradeoffRows);

    private void UpdateTradeoffChart(RecommendationRowViewModel[] comparable)
    {
        _tradeoffRows = comparable;
        OnPropertyChanged(nameof(HasTradeoffData));

        if (!HasTradeoffData)
        {
            TradeoffChart.Clear();
            return;
        }

        (string Name, double Bytes, double Nanoseconds, bool IsPareto)[] points = comparable
                                                                                  .Select(static recommendation => (recommendation.StructureName, (double)recommendation.GeneratedBytes, recommendation.CorrectedNanosecondsPerQuery!.Value, recommendation.IsParetoOptimal))
                                                                                  .ToArray();
        TradeoffChart.Update(AnalyzerChartFactory.CreateTradeoff(points, UseTradeoffLogScale, _palette));
    }

    private void ClearPublishedRecommendations(string message)
    {
        _rows.Clear();
        PublishRows();
        SelectedRecommendation = null;
        UpdateTradeoffChart([]);
        PlanningMessage = message;
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct BenchmarkCacheKey(StructureType Structure, BenchmarkWorkloadKind Workload, int SampleCount);
}