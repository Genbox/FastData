using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Library.Analysis.Enums;
using Genbox.FastData.Library.Benchmarking;
using Genbox.FastData.Library.Analysis.Orchestration;
using Genbox.FastData.Library.Analysis.Segments;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Analyzer.UI.Features.Recommendations;
using Genbox.FastData.Analyzer.UI.Presentation.Charts;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;

namespace Genbox.FastData.Analyzer.UI.Tests.Features.Recommendations;

public class RecommendationsTabViewModelTests
{
    [Fact]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The test owns the tasks used to sequence incremental publication.")]
    public async Task Apply_PublishesRowsWhilePlanningAndPreservesSelection()
    {
        TaskCompletionSource candidateStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseCandidate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeBenchmarkService worker = new FakeBenchmarkService(async (request, token) =>
        {
            if (request.Structure == StructureType.Array)
            {
                candidateStarted.TrySetResult();
                await releaseCandidate.Task.WaitAsync(token);
            }

            return CreatePlan(request, StructureType.HashTable);
        });
        using RecommendationsTabViewModel viewModel = new RecommendationsTabViewModel(worker);
        Task planning = viewModel.ApplyAsync(await AnalyzeAsync([1, 3, 5]), TestContext.Current.CancellationToken);
        await candidateStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
        Assert.True(viewModel.IsPlanning);
        RecommendationRowViewModel first = Assert.Single(viewModel.Recommendations);
        Assert.True(viewModel.RunBenchmarkCommand.CanExecute(first));
        Assert.False(viewModel.BenchmarkAllCommand.CanExecute(null));
        viewModel.SelectedRecommendation = first;
        releaseCandidate.TrySetResult();
        await planning;
        Assert.False(viewModel.IsPlanning);
        Assert.True(viewModel.Recommendations.Count > 1);
        Assert.True(viewModel.BenchmarkAllCommand.CanExecute(null));
        Assert.Same(first, viewModel.SelectedRecommendation);
    }

    [Fact]
    public async Task Apply_CandidateFailureIsIsolatedAndLaterCandidatesRemainVisible()
    {
        AnalysisResult analysis = await AnalyzeAsync(Enumerable.Range(0, 64).ToArray());
        FakeBenchmarkService worker = new FakeBenchmarkService((request, _) =>
        {
            if (request.Structure == StructureType.Pgm)
                return Task.FromException<BenchmarkPlanResult>(new InvalidOperationException("PGM planning failed."));

            return Task.FromResult(CreatePlan(request, StructureType.HashTable));
        });
        using RecommendationsTabViewModel viewModel = new RecommendationsTabViewModel(worker);

        await viewModel.ApplyAsync(analysis, TestContext.Current.CancellationToken);

        RecommendationRowViewModel unavailable = Assert.Single(viewModel.UnavailableRecommendations, static candidate => candidate.StructureName == "PGM index");
        Assert.Contains("PGM planning failed", unavailable.Reason, StringComparison.Ordinal);
        RecommendationRowViewModel unsupported = Assert.Single(viewModel.RecommendationsView, static row => row.StructureType == StructureType.Pgm);
        Assert.False(unsupported.IsSupported);
        Assert.Equal(unavailable.Reason, unsupported.Reason);
        Assert.False(viewModel.RunBenchmarkCommand.CanExecute(unsupported));
        viewModel.SelectedRecommendation = unsupported;
        Assert.Equal("PGM planning failed.", viewModel.SelectedRecommendation.Reason);
        Assert.DoesNotContain(viewModel.Recommendations, static recommendation => recommendation.StructureType == StructureType.Pgm);
        Assert.Contains(viewModel.Recommendations, static recommendation => recommendation.StructureType == StructureType.Range);
        Assert.Contains(viewModel.Recommendations, static recommendation => recommendation.StructureType == StructureType.RrrBitVector);
        Assert.Contains("unavailable", viewModel.PlanningMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Benchmark_RemeasuresAndRestoresLatestResultsOnWorkloadChangesWithoutReplanning()
    {
        AnalysisResult analysis = await AnalyzeAsync([1, 3, 5, 7]);
        FakeBenchmarkService worker = CreatePlanningWorker(StructureType.HashTable);
        using RecommendationsTabViewModel viewModel = new RecommendationsTabViewModel(worker);
        await viewModel.ApplyAsync(analysis, TestContext.Current.CancellationToken);
        int planRequestCount = worker.Requests.Length;
        RecommendationRowViewModel conditional = Assert.Single(viewModel.Recommendations, static recommendation => recommendation.StructureType == StructureType.Conditional);

        await viewModel.BenchmarkRecommendationAsync(conditional, TestContext.Current.CancellationToken);

        BenchmarkCall mixedRequest = Assert.IsType<BenchmarkCall>(Assert.Single(worker.Requests.Skip(planRequestCount)));
        Assert.Equal(BenchmarkWorkloadKind.Mixed, mixedRequest.Workload.Kind);
        Assert.Null(mixedRequest.Workload.QueryCount);
        Assert.Equal(0.5d, mixedRequest.Workload.HitRatio);
        Assert.True(conditional.MeasurementDetails.HasBenchmarkResult);
        BenchmarkResult firstResult = Assert.IsType<BenchmarkResult>(conditional.BenchmarkResult);

        await viewModel.BenchmarkRecommendationAsync(conditional, TestContext.Current.CancellationToken);
        BenchmarkResult latestMixedResult = Assert.IsType<BenchmarkResult>(conditional.BenchmarkResult);
        Assert.NotSame(firstResult, latestMixedResult);
        Assert.Equal(2, worker.Requests.Count(static request => request is BenchmarkCall));

        viewModel.SelectedWorkload = Assert.Single(RecommendationsTabViewModel.WorkloadOptions, static option => option.Name == "Existing");
        Assert.False(conditional.MeasurementDetails.HasBenchmarkResult);
        await viewModel.BenchmarkRecommendationAsync(conditional, TestContext.Current.CancellationToken);
        BenchmarkResult existingResult = Assert.IsType<BenchmarkResult>(conditional.BenchmarkResult);
        Assert.Equal(BenchmarkWorkloadKind.Existing, existingResult.Workload);

        viewModel.SelectedWorkload = Assert.Single(RecommendationsTabViewModel.WorkloadOptions, static option => option.Name == "Mixed");
        Assert.True(conditional.MeasurementDetails.HasBenchmarkResult);
        Assert.Same(latestMixedResult, conditional.BenchmarkResult);
        viewModel.SelectedWorkload = Assert.Single(RecommendationsTabViewModel.WorkloadOptions, static option => option.Name == "Existing");
        Assert.Same(existingResult, conditional.BenchmarkResult);
        Assert.Equal(3, worker.Requests.Count(static request => request is BenchmarkCall));
        Assert.Equal(planRequestCount, worker.Requests.Count(static request => request is PlanCall));
    }

    [Fact]
    public async Task Benchmark_SyntheticResultsSetExactFastestSmallestAndParetoFlags()
    {
        Dictionary<StructureType, (long Bytes, bool Partial)> memory = new Dictionary<StructureType, (long Bytes, bool Partial)>
        {
            [StructureType.Array] = (100, false),
            [StructureType.BinarySearch] = (200, false),
            [StructureType.HashTable] = (80, false),
            [StructureType.Conditional] = (300, false),
            [StructureType.Pgm] = (1, true),
            [StructureType.BloomFilter] = (1, false),
            [StructureType.Range] = (150, false)
        };
        Dictionary<StructureType, double> measurements = new Dictionary<StructureType, double>
        {
            [StructureType.Array] = 10,
            [StructureType.BinarySearch] = 8,
            [StructureType.HashTable] = 12,
            [StructureType.Conditional] = 14,
            [StructureType.Pgm] = 1,
            [StructureType.BloomFilter] = 0.5
        };
        FakeBenchmarkService worker = new FakeBenchmarkService((request, _) => Task.FromResult(CreatePlan(request, StructureType.Range, structure => memory.TryGetValue(structure, out (long Bytes, bool Partial) value) ? value : (500, false))))
        {
            Measurement = structure => measurements.TryGetValue(structure, out double value) ? value : 20
        };
        using RecommendationsTabViewModel viewModel = new RecommendationsTabViewModel(worker);
        await viewModel.ApplyAsync(await AnalyzeAsync(Enumerable.Range(0, 64).ToArray()), TestContext.Current.CancellationToken);

        RecommendationRowViewModel array = Find(viewModel, StructureType.Array);
        RecommendationRowViewModel binarySearch = Find(viewModel, StructureType.BinarySearch);
        RecommendationRowViewModel hashTable = Find(viewModel, StructureType.HashTable);
        RecommendationRowViewModel conditional = Find(viewModel, StructureType.Conditional);
        RecommendationRowViewModel pgm = Find(viewModel, StructureType.Pgm);
        RecommendationRowViewModel bloom = Find(viewModel, StructureType.BloomFilter);

        foreach (RecommendationRowViewModel recommendation in new[] { array, binarySearch, hashTable, conditional, pgm, bloom })
            await viewModel.BenchmarkRecommendationAsync(recommendation, TestContext.Current.CancellationToken);

        Assert.True(pgm.IsFastest);
        Assert.False(pgm.IsSmallest);
        Assert.False(pgm.IsParetoOptimal);
        Assert.True(hashTable.IsSmallest);
        Assert.True(hashTable.IsParetoOptimal);
        Assert.True(array.IsParetoOptimal);
        Assert.True(binarySearch.IsParetoOptimal);
        Assert.False(conditional.IsParetoOptimal);
        Assert.False(bloom.IsFastest);
        Assert.False(bloom.IsSmallest);
        Assert.False(bloom.IsParetoOptimal);

        viewModel.SelectedWorkload = Assert.Single(RecommendationsTabViewModel.WorkloadOptions, static option => option.Kind == BenchmarkWorkloadKind.Existing);
        Assert.All(viewModel.Recommendations, static candidate =>
        {
            Assert.False(candidate.IsFastest);
            Assert.False(candidate.IsParetoOptimal);
        });
        Assert.True(hashTable.IsSmallest);
    }

    [Fact]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The test owns the TaskCompletionSource or task being awaited; awaiting it is how the test sequences the operation.")]
    public async Task Apply_NewerDatasetCancelsOldPlanningAndRejectsStalePublication()
    {
        TaskCompletionSource firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool firstCancellationObserved = false;
        Exception? firstWaitHandleFailure = null;
        FakeBenchmarkService worker = new FakeBenchmarkService(async (request, token) =>
        {
            bool isFirstDataset = Equals(request.Dataset.Keys.GetValue(0), 1);

            if (isFirstDataset && request.Structure == StructureType.Auto)
            {
                firstStarted.TrySetResult();
                await releaseFirst.Task;
                firstCancellationObserved = token.IsCancellationRequested;

                try
                {
                    Assert.True(token.WaitHandle.WaitOne(0));
                }
                catch (Exception exception)
                {
                    firstWaitHandleFailure = exception;
                }

                return CreatePlan(request, StructureType.Range);
            }

            return CreatePlan(request, StructureType.HashTable);
        });
        using RecommendationsTabViewModel viewModel = new RecommendationsTabViewModel(worker);
        AnalysisResult firstAnalysis = await AnalyzeAsync([1, 2]);
        AnalysisResult secondAnalysis = await AnalyzeAsync([100, 200]);

        Task firstApply = viewModel.ApplyAsync(firstAnalysis, TestContext.Current.CancellationToken);
        await firstStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
        await viewModel.ApplyAsync(secondAnalysis, TestContext.Current.CancellationToken);

        releaseFirst.TrySetResult();
        await firstApply;
        Assert.True(firstCancellationObserved);
        Assert.Null(firstWaitHandleFailure);

        RecommendationRowViewModel defaultRecommendation = Assert.Single(viewModel.Recommendations, static recommendation => recommendation.IsDefault);
        Assert.Equal(StructureType.HashTable, defaultRecommendation.StructureType);
        Assert.Equal("Hash table", defaultRecommendation.StructureName);
    }

    [Fact]
    public async Task CancelBenchmark_CancelsWorkerWithoutPublishingAnError()
    {
        TaskCompletionSource benchmarkStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeBenchmarkService worker = CreatePlanningWorker(StructureType.HashTable);
        worker.Benchmark = async (request, token) =>
        {
            benchmarkStarted.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return CreateMeasuredResult(request);
        };
        using RecommendationsTabViewModel viewModel = new RecommendationsTabViewModel(worker);
        await viewModel.ApplyAsync(await AnalyzeAsync([1, 3, 5]), TestContext.Current.CancellationToken);
        RecommendationRowViewModel row = Find(viewModel, StructureType.Conditional);

        Task benchmark = viewModel.BenchmarkRecommendationAsync(row, TestContext.Current.CancellationToken);
        await benchmarkStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
        Assert.All(viewModel.Recommendations, candidate => Assert.False(viewModel.RunBenchmarkCommand.CanExecute(candidate)));
        viewModel.CancelBenchmarkCommand.Execute(null);
        await benchmark;

        Assert.False(viewModel.IsBenchmarking);
        Assert.False(row.IsBenchmarking);
        Assert.All(viewModel.Recommendations, candidate => Assert.True(viewModel.RunBenchmarkCommand.CanExecute(candidate)));
        Assert.False(row.MeasurementDetails.HasBenchmarkResult);
        Assert.False(row.MeasurementDetails.HasBenchmarkError);
    }

    [Fact]
    public async Task Benchmark_UpdatesComparisonBarsAndSizeSpeedChart()
    {
        FakeBenchmarkService worker = CreateMeasuringWorker();
        using RecommendationsTabViewModel viewModel = new RecommendationsTabViewModel(worker);
        await viewModel.ApplyAsync(await AnalyzeAsync(["a", "bb", "ccc"]), TestContext.Current.CancellationToken);
        RecommendationRowViewModel array = Find(viewModel, StructureType.Array);
        RecommendationRowViewModel perfectHash = Find(viewModel, StructureType.HashTablePerfect);

        Assert.False(viewModel.HasTradeoffData);
        Assert.All(viewModel.Recommendations, static row => Assert.Equal(0.0d, row.TimeBar));

        await viewModel.BenchmarkRecommendationAsync(array, TestContext.Current.CancellationToken);
        await viewModel.BenchmarkRecommendationAsync(perfectHash, TestContext.Current.CancellationToken);

        Assert.True(viewModel.HasTradeoffData);
        Assert.NotEmpty(viewModel.TradeoffChart.Series);
        Assert.Equal(1.0d, array.TimeBar);
        Assert.Equal(0.8d, perfectHash.TimeBar, 6);
        Assert.All(viewModel.Recommendations, static row => Assert.InRange(row.SizeBar, 0.0d, 1.0d));
        Assert.True(perfectHash.SizeBar > array.SizeBar);
        Assert.Equal(1.0d, array.Efficiency);
        Assert.Equal(0.5d, perfectHash.Efficiency);
        Assert.Same(array, viewModel.RecommendationsView[0]);
        Assert.Same(perfectHash, viewModel.RecommendationsView[1]);
        Assert.True(viewModel.TradeoffChart.YAxes[0].MinLimit < Math.Log10(8.0d));
        Assert.True(viewModel.TradeoffChart.YAxes[0].MaxLimit > Math.Log10(10.0d));
        viewModel.TradeoffScaleIndex = 0;
        Assert.True(viewModel.TradeoffChart.YAxes[0].MinLimit > 0.0d);
        Assert.True(viewModel.TradeoffChart.YAxes[0].MinLimit < 8.0d);
        Assert.True(viewModel.TradeoffChart.YAxes[0].MaxLimit > 10.0d);
        Assert.True(viewModel.TradeoffChart.XAxes[0].MinLimit < Math.Log10(200));
        Assert.True(viewModel.TradeoffChart.XAxes[0].MaxLimit > Math.Log10(500));
    }

    private static FakeBenchmarkService CreatePlanningWorker(StructureType automaticWinner) => new FakeBenchmarkService((request, _) => Task.FromResult(CreatePlan(request, automaticWinner)));

    private static FakeBenchmarkService CreateMeasuringWorker() => new FakeBenchmarkService((request, _) => Task.FromResult(CreatePlan(request, StructureType.HashTable)))
    {
        Benchmark = (request, _) => Task.FromResult(CreateMeasuredResult(request))
    };

    private static RecommendationRowViewModel Find(RecommendationsTabViewModel viewModel, StructureType structure) => Assert.Single(viewModel.Recommendations, recommendation => recommendation.StructureType == structure);

    private static async Task<AnalysisResult> AnalyzeAsync<T>(T[] values)
    {
        AnalyzerFileAnalysisService service = new AnalyzerFileAnalysisService();
        return await service.AnalyzeAsync(values, SegmentAnalysisConfig.MinimumSegmentSize, null, TestContext.Current.CancellationToken);
    }

    private static BenchmarkPlanResult CreatePlan(PlanCall request,
                                                  StructureType automaticWinner,
                                                  Func<StructureType, (long Bytes, bool Partial)>? memory = null)
    {
        StructureType actualStructure = request.Structure == StructureType.Auto ? automaticWinner : request.Structure;
        (long bytes, bool partial) = memory?.Invoke(actualStructure) ?? (128, false);
        GenerationMemoryInfo generatedMemory = partial
            ? new GenerationMemoryInfo(bytes, true, "Partial synthetic estimate.", [new GenerationMemoryComponent("unknown", null, true)])
            : new GenerationMemoryInfo(bytes, false, null, [new GenerationMemoryComponent("data", bytes, false)]);
        HashFunctionMetadata? hash = actualStructure == StructureType.HashTablePerfect && request.Dataset.DataType == TypeCode.String
            ? new HashFunctionMetadata("SyntheticPerfectHash", 1, true, 2)
            : null;
        BenchmarkPlanResult plan = new BenchmarkPlanResult(request.Structure, actualStructure, generatedMemory, [new EarlyExitInfo("Synthetic", 1)], hash, IsApproximate: actualStructure == StructureType.BloomFilter);

        return plan;
    }

    private static BenchmarkResult CreateMeasuredResult(BenchmarkCall request)
    {
        StructureType structure = request.Structure;
        long bytes = structure == StructureType.Array ? 200 : 500;
        HashFunctionMetadata? hash = structure == StructureType.HashTablePerfect ? new HashFunctionMetadata("MeasuredHash", 1, true, 2) : null;
        BenchmarkPlanResult plan = new BenchmarkPlanResult(structure, structure,
            new GenerationMemoryInfo(bytes, false, "Measured memory layout.", [new GenerationMemoryComponent("measured-data", bytes, false)]),
            [new EarlyExitInfo("MeasuredLength`1", 1), new EarlyExitInfo("MeasuredHash", 1)], hash);
        BenchmarkTimingStatistics timing = new BenchmarkTimingStatistics(structure == StructureType.Array ? 10 : 8, 90, 110, 100, 5, 7, 1);
        BenchmarkResult result = new BenchmarkResult(plan, request.Workload.Kind, BenchmarkLimits.DefaultQueryCount / 2,
            new BenchmarkExecutionResult(BenchmarkLimits.DefaultQueryCount, BenchmarkLimits.DefaultQueryCount / 2, 0, timing, timing, timing.NanosecondsPerQuery, 9.5));
        return result;
    }

    private abstract record ServiceCall(BenchmarkDataset Dataset, StructureType Structure);
    private sealed record PlanCall(BenchmarkDataset Dataset, StructureType Structure) : ServiceCall(Dataset, Structure);
    private sealed record BenchmarkCall(BenchmarkDataset Dataset, StructureType Structure, BenchmarkWorkloadSpec Workload, BenchmarkRunSettings Settings) : ServiceCall(Dataset, Structure);

    private sealed class FakeBenchmarkService(Func<PlanCall, CancellationToken, Task<BenchmarkPlanResult>> plan) : IBenchmarkService
    {
        private readonly Lock _lock = new Lock();
        private readonly List<ServiceCall> _requests = [];
        private int _active;
        public int MaximumConcurrency { get; private set; }
        public Func<BenchmarkCall, CancellationToken, Task<BenchmarkResult>>? Benchmark { get; set; }
        public Func<StructureType, double> Measurement { get; init; } = _ => 10;

        public ServiceCall[] Requests
        {
            get
            {
                lock (_lock) return _requests.ToArray();
            }
        }

        public Task<BenchmarkPlanResult> PlanAsync(BenchmarkDataset dataset, StructureType structure, CancellationToken token = default)
        {
            PlanCall request = new PlanCall(dataset, structure);
            return RecordAsync(request, () => plan(request, token));
        }

        public Task<BenchmarkResult> BenchmarkAsync(BenchmarkDataset dataset, StructureType structure, BenchmarkWorkloadSpec workload, BenchmarkRunSettings settings, CancellationToken token = default)
        {
            BenchmarkCall request = new BenchmarkCall(dataset, structure, workload, settings);
            return RecordAsync(request, async () => Benchmark != null
                ? await Benchmark(request, token)
                : CreateResult(request, await plan(new PlanCall(dataset, structure), token), Measurement(structure)));
        }

        public Task<GeneratedFastDataSource> GetSourceAsync(BenchmarkDataset dataset, StructureType structure, GeneratedLanguage language, CancellationToken token = default) => throw new NotSupportedException();

        private static BenchmarkResult CreateResult(BenchmarkCall request, BenchmarkPlanResult plan, double corrected)
        {
            BenchmarkWorkloadKind workload = request.Workload.Kind;
            int queryCount = workload switch
            {
                BenchmarkWorkloadKind.Existing or BenchmarkWorkloadKind.Missing => request.Dataset.Keys.Length,
                _ => BenchmarkLimits.DefaultQueryCount
            };
            int hitCount = workload switch
            {
                BenchmarkWorkloadKind.Existing => queryCount,
                BenchmarkWorkloadKind.Mixed => queryCount / 2,
                _ => 0
            };
            BenchmarkTimingStatistics timing = new BenchmarkTimingStatistics(corrected + 1, 90, 110, 100, 5, 7, 1);
            BenchmarkResult result = new BenchmarkResult(plan, workload, hitCount, new BenchmarkExecutionResult(queryCount, hitCount, 0, timing, timing, corrected, corrected));
            return result;
        }

        private async Task<T> RecordAsync<T>(ServiceCall request, Func<Task<T>> action)
        {
            lock (_lock)
            {
                _requests.Add(request);
                MaximumConcurrency = Math.Max(MaximumConcurrency, ++_active);
            }

            try
            {
                await Task.Yield();
                return await action();
            }
            finally
            {
                lock (_lock) _active--;
            }
        }
    }
}