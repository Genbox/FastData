using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Library.Benchmarking;
using Genbox.FastData.Enums;

namespace Genbox.FastData.Analyzer.UI.Benchmarking;

/// <summary>Prepares and retains generated programs in the Analyzer; the runner only executes supplied C#.</summary>
/// <remarks>The generation gate owns no wait handle, so disposal only cancels outstanding work.</remarks>
[SuppressMessage("IDisposableAnalyzers.Correctness", "IDISP002:Dispose member", Justification = "Outstanding requests still release the gate and link the shutdown token after disposal; neither owns unmanaged resources.")]
[SuppressMessage("Major Code Smell", "S2930:Dispose IDisposables", Justification = "Outstanding requests still link the shutdown token after disposal.")]
internal sealed class BenchmarkService(IBenchmarkRunner runner, Func<BenchmarkDataset, StructureType, CancellationToken, GeneratedFastDataSource>? generate = null) : IBenchmarkService, IDisposable
{
    // Generators are synchronous. Keep their work off the UI thread and serialize access to template and analysis caches.
    private readonly SemaphoreSlim _generationGate = new SemaphoreSlim(1, 1);
    private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();

    public Task<BenchmarkPlanResult> PlanAsync(BenchmarkDataset dataset, StructureType structure, CancellationToken token = default) =>
        GenerateAsync(() => dataset.Plan(structure), token);

    public async Task<string> GetSourceAsync(BenchmarkDataset dataset, StructureType structure, GeneratedLanguage language, CancellationToken token = default)
    {
        GeneratedFastDataSource generated = await GenerateAsync(linked => language == GeneratedLanguage.CSharp
            ? GetOrGenerate(dataset, structure, linked)
            : GeneratedSourceBuilder.Build(dataset, structure, language, linked), token).ConfigureAwait(false);
        return generated.Plan.IsApplicable ? generated.Source : throw new InvalidOperationException(generated.Plan.InapplicableReason);
    }

    public async Task<BenchmarkResult> BenchmarkAsync(BenchmarkDataset dataset, StructureType structure, BenchmarkWorkloadSpec workload, BenchmarkRunSettings settings, CancellationToken token = default)
    {
        (GeneratedFastDataSource generated, GeneratedBenchmarkWorkload? queries) = await GenerateAsync(linked =>
        {
            GeneratedFastDataSource program = GetOrGenerate(dataset, structure, linked);
            return (program, program.Plan.IsApplicable ? BenchmarkWorkloadGenerator.Generate(dataset, workload) : null);
        }, token).ConfigureAwait(false);

        BenchmarkPlanResult plan = generated.Plan;
        if (queries == null)
            return new BenchmarkResult(plan, workload.Kind, 0, null, plan.InapplicableReason);
        if (queries.UnavailableReason != null)
            return new BenchmarkResult(plan, workload.Kind, 0, null, queries.UnavailableReason);

        // The IR backends inline the hash into the lookup, so there is no standalone hash method to time separately.
        BenchmarkExecutionRequest execution = new BenchmarkExecutionRequest(generated.Source, GeneratedSourceBuilder.LookupTypeName, queries.Queries!, queries.ExpectedHits,
            plan.IsApproximate, settings);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, _shutdown.Token);
        BenchmarkExecutionResult result = await runner.ExecuteAsync(execution, linked.Token).ConfigureAwait(false);
        return new BenchmarkResult(plan, workload.Kind, queries.HitCount, result);
    }

    public void Dispose() => _shutdown.Cancel();

    private Task<T> GenerateAsync<T>(Func<T> work, CancellationToken token) => GenerateAsync(_ => work(), token);

    private async Task<T> GenerateAsync<T>(Func<CancellationToken, T> work, CancellationToken token)
    {
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, _shutdown.Token);
        await _generationGate.WaitAsync(linked.Token).ConfigureAwait(false);

        try
        {
            return await Task.Run(() => work(linked.Token), linked.Token).ConfigureAwait(false);
        }
        finally
        {
            _generationGate.Release();
        }
    }

    private GeneratedFastDataSource GetOrGenerate(BenchmarkDataset dataset, StructureType structure, CancellationToken token)
    {
        Dictionary<StructureType, GeneratedFastDataSource> programs = dataset.Programs;
        if (programs.TryGetValue(structure, out GeneratedFastDataSource? generated))
            return generated;

        generated = generate != null ? generate(dataset, structure, token) : GeneratedSourceBuilder.Build(dataset, structure, GeneratedLanguage.CSharp, token);
        token.ThrowIfCancellationRequested();
        programs.Add(structure, generated);

        if (generated.Plan.ActualStructureId is {} actualStructure && actualStructure != structure)
            programs.TryAdd(actualStructure, generated with { Plan = generated.Plan with { RequestedStructureId = actualStructure } });

        return generated;
    }
}