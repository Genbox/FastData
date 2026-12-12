using Genbox.FastData.Library.Benchmarking;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Analyzer.UI.Features.Recommendations;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators;

namespace Genbox.FastData.Analyzer.UI.Tests.Benchmarking;

public sealed class BenchmarkServiceTests : IDisposable
{
    private static readonly BenchmarkDataset Int32Dataset = new BenchmarkDataset(TypeCode.Int32, new[] { 1, 3, 5 });
    private readonly BenchmarkExecutionQueue _queue = new BenchmarkExecutionQueue();
    private readonly BenchmarkService _service;

    public BenchmarkServiceTests()
    {
        _service = new BenchmarkService(_queue);
    }

    public void Dispose()
    {
        _service.Dispose();
        _queue.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Preparation_CancelsPreparationAndAllowsAnotherRequest(bool planning)
    {
        BenchmarkDataset dataset = new BenchmarkDataset(TypeCode.Int32, new[] { 1, 3, 5 });
        bool preparationStarted = false;
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using BenchmarkService service = new BenchmarkService(_queue, (input, structure, token) =>
        {
            CancelDuringPreparation(token);
            return GeneratedSourceBuilder.Build(input, structure, GeneratedLanguage.CSharp, token);
        });

        // Planning has no generation hook, so it observes a token canceled before the request is sent.
        if (planning)
            await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => planning ? service.PlanAsync(dataset, StructureType.Array, cancellation.Token) : service.BenchmarkAsync(dataset, StructureType.Array, new BenchmarkWorkloadSpec(BenchmarkWorkloadKind.Existing), new BenchmarkRunSettings(1, 1, 1), cancellation.Token));
        Assert.Equal(!planning, preparationStarted);

        BenchmarkPlanResult next = await service.PlanAsync(Int32Dataset, StructureType.Array, TestContext.Current.CancellationToken);
        Assert.True(next.IsApplicable);

        void CancelDuringPreparation(CancellationToken token)
        {
            preparationStarted = true;
            cancellation.Cancel();
            token.ThrowIfCancellationRequested();
        }
    }

    [Fact]
    public async Task Benchmark_CompilesAndTimesTheGeneratedContainsMethod()
    {
        BenchmarkPlanResult plan = await _service.PlanAsync(Int32Dataset, StructureType.Conditional, TestContext.Current.CancellationToken);
        BenchmarkResult result = await _service.BenchmarkAsync(Int32Dataset,
            StructureType.Conditional,
            new BenchmarkWorkloadSpec(BenchmarkWorkloadKind.Mixed, 32, Seed: 42),
            new BenchmarkRunSettings(1, 3, 2), TestContext.Current.CancellationToken);

        Assert.Equal(StructureType.Conditional, plan.RequestedStructureId);
        Assert.Equal(StructureType.Conditional, plan.ActualStructureId);
        Assert.True(plan.IsApplicable);
        Assert.Null(plan.Hash);
        Assert.False(new RecommendationPlanDetails(plan).HasHashFunction);
        Assert.True(result.IsAvailable, result.UnavailableReason);
        Assert.Equal(StructureType.Conditional, result.Plan.ActualStructureId);
        Assert.Equal(32, result.Execution!.QueryCount);
        Assert.Equal(16, result.WorkloadHitCount);
        Assert.Equal(16, result.Execution.ActualFoundCount);
        Assert.Equal(0, result.Execution.FalsePositiveCount);
        Assert.Equal(3, result.Execution.Baseline.SampleCount);
        Assert.Equal(3, result.Execution.Timing.SampleCount);
        Assert.InRange(result.Execution.CorrectedNanosecondsPerQuery, 0, result.Execution.Timing.NanosecondsPerQuery);
    }

    [Fact]
    public async Task BloomBenchmark_ReportsFalsePositivesWithoutFalseNegatives()
    {
        BenchmarkResult result = await _service.BenchmarkAsync(Int32Dataset,
            StructureType.BloomFilter,
            new BenchmarkWorkloadSpec(BenchmarkWorkloadKind.Mixed, 64, Seed: 42),
            new BenchmarkRunSettings(1, 3, 1), TestContext.Current.CancellationToken);

        Assert.True(result.IsAvailable, result.UnavailableReason);
        Assert.True(result.IsApproximate);
        Assert.Equal(result.WorkloadHitCount + result.Execution!.FalsePositiveCount, result.Execution.ActualFoundCount);
        GenerationMemoryComponent words = Assert.Single(Assert.IsType<GenerationMemoryInfo>(result.Plan.MemoryUsage).Components, static component => component.Name == "structure");
        Assert.True(words.Bytes > 0);
        Assert.Equal(0, Assert.Single(Assert.IsType<GenerationMemoryInfo>(result.Plan.MemoryUsage).Components, static component => component.Name == "keys").Bytes);
    }

    [Fact]
    public async Task Source_GeneratesTheLookupInEveryLanguage()
    {
        foreach (GeneratedLanguage language in Enum.GetValues<GeneratedLanguage>())
        {
            GeneratedFastDataSource generated = await _service.GetSourceAsync(Int32Dataset, StructureType.Array, language, TestContext.Current.CancellationToken);

            Assert.Contains("FastDataLookup", generated.Source, StringComparison.Ordinal);
            Assert.Equal(StructureType.Array, generated.Plan.ActualStructureId);
        }
    }

    private sealed class RecordingRunner : IBenchmarkRunner
    {
        internal List<BenchmarkExecutionRequest> Requests { get; } = new List<BenchmarkExecutionRequest>();

        public Task<BenchmarkExecutionResult> ExecuteAsync(BenchmarkExecutionRequest request, CancellationToken token = default)
        {
            Requests.Add(request);
            BenchmarkTimingStatistics timing = new BenchmarkTimingStatistics(10, 10, 10, 10, 0, 1, 3);
            BenchmarkExecutionResult result = new BenchmarkExecutionResult(request.Queries.Length,
                request.ExpectedHits.Count(static hit => hit), 0, timing, timing, 0.5, 0.75);
            return Task.FromResult(result);
        }
    }
}