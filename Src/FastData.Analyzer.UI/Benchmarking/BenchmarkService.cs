using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Library.Benchmarking;
using Genbox.FastData.Enums;

namespace Genbox.FastData.Analyzer.UI.Benchmarking;

/// <summary>Prepares and retains generated programs in the Analyzer; the runner only executes supplied C#.</summary>
/// <remarks>The generation gate owns no wait handle, so disposal only cancels outstanding work.</remarks>
[SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP002:Dispose member", Justification = "Outstanding requests still release the gate and link the shutdown token after disposal; neither owns unmanaged resources.")]
[SuppressMessage("Major Code Smell", "S2930:Dispose IDisposables", Justification = "Outstanding requests still link the shutdown token after disposal.")]
internal sealed class BenchmarkService(IBenchmarkRunner runner, Func<BenchmarkDataset, StructureType, GeneratedLanguage, CancellationToken, GeneratedFastDataSource>? generate = null) : IBenchmarkService, IDisposable
{
    private readonly Func<BenchmarkDataset, StructureType, GeneratedLanguage, CancellationToken, GeneratedFastDataSource> _generate = generate ?? GeneratedSourceBuilder.Build;

    // Generators are synchronous. Keep their work off the UI thread and serialize access to template and analysis caches.
    private readonly SemaphoreSlim _generationGate = new SemaphoreSlim(1, 1);
    private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();

    public Task<BenchmarkPlanResult> PlanAsync(BenchmarkDataset dataset, StructureType structure, CancellationToken token = default) =>
        GenerateAsync(linked => dataset.Plan(structure, linked), token);

    public Task<GeneratedFastDataSource> GetSourceAsync(BenchmarkDataset dataset, StructureType structure, GeneratedLanguage language, CancellationToken token = default) =>
        GenerateAsync(linked => GetOrGenerate(dataset, structure, language, linked), token);

    public async Task<BenchmarkResult> BenchmarkAsync(BenchmarkDataset dataset, StructureType structure, BenchmarkWorkloadSpec workload, BenchmarkRunSettings settings, CancellationToken token = default)
    {
        using CancellationTokenSource request = CancellationTokenSource.CreateLinkedTokenSource(token, _shutdown.Token);
        request.CancelAfter(settings.Timeout);

        try
        {
            return await RunBenchmarkAsync(dataset, structure, workload, settings, request.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (request.IsCancellationRequested && !token.IsCancellationRequested && !_shutdown.IsCancellationRequested)
        {
            throw new TimeoutException($"The benchmark exceeded the {settings.TimeoutSeconds}-second timeout including preparation.", exception);
        }
    }

    private async Task<BenchmarkResult> RunBenchmarkAsync(BenchmarkDataset dataset, StructureType structure, BenchmarkWorkloadSpec workload, BenchmarkRunSettings settings, CancellationToken token)
    {
        (BenchmarkPlanResult plan, string source, GeneratedBenchmarkWorkload queries) = await WithGenerationGateAsync(linked =>
        {
            GeneratedBenchmarkWorkload data = dataset.GetWorkload(workload, linked);
            if (data.UnavailableReason != null)
                return (dataset.Plan(structure, linked), string.Empty, data);

            GeneratedFastDataSource program = GetOrGenerate(dataset, structure, GeneratedLanguage.CSharp, linked);
            return (program.Plan, program.Source, data);
        }, token).ConfigureAwait(false);

        token.ThrowIfCancellationRequested();
        if (!plan.IsApplicable || queries.UnavailableReason != null)
            return new BenchmarkResult(plan, workload.Kind, 0, null, plan.InapplicableReason ?? queries.UnavailableReason);

        // The IR backends inline the hash into the lookup, so there is no standalone hash method to time separately.
        BenchmarkExecutionRequest execution = new BenchmarkExecutionRequest(source, GeneratedSourceBuilder.LookupTypeName, queries.Queries!, queries.ExpectedHits,
            plan.IsApproximate, settings);
        BenchmarkExecutionResult result = await runner.ExecuteAsync(execution, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return new BenchmarkResult(plan, workload.Kind, queries.HitCount, result) { OutsideDomainMissCount = queries.OutsideDomainMissCount };
    }

    public void Dispose() => _shutdown.Cancel();

    private async Task<T> GenerateAsync<T>(Func<CancellationToken, T> work, CancellationToken token)
    {
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, _shutdown.Token);
        return await WithGenerationGateAsync(work, linked.Token).ConfigureAwait(false);
    }

    private async Task<T> WithGenerationGateAsync<T>(Func<CancellationToken, T> work, CancellationToken token)
    {
        await _generationGate.WaitAsync(token).ConfigureAwait(false);

        try
        {
            T result = await Task.Run(() => work(token), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return result;
        }
        finally
        {
            _generationGate.Release();
        }
    }

    private GeneratedFastDataSource GetOrGenerate(BenchmarkDataset dataset, StructureType structure, GeneratedLanguage language, CancellationToken token)
    {
        if (dataset.Programs.TryGetValue((language, structure), out GeneratedFastDataSource? generated))
            return generated;

        generated = _generate(dataset, structure, language, token);
        token.ThrowIfCancellationRequested();

        // Retain failures as well as successful programs. Auto may resolve differently for another target.
        dataset.Programs.Add((language, structure), generated);

        if (generated.Plan.ActualStructureId is {} actualStructure && actualStructure != structure)
            dataset.Programs.TryAdd((language, actualStructure), generated with { Plan = generated.Plan with { RequestedStructureId = actualStructure } });

        return generated;
    }
}