using Genbox.FastData.Generator.Harness.Execution;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Generator.Harness.Benchmarks;

internal sealed class HarnessBenchmark(HarnessBackend backend, DockerManager manager) : BenchmarkBase
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "FastData.Library.Ir.Benchmarks", Guid.NewGuid().ToString("N"));
    public override string Name => backend.Name;

    protected override string Render(ITestData data)
    {
        BenchmarkQueries queries = data.GetBenchmarkQueries();
        return data.Generate(new HarnessSourceGenerator(backend, emitter => backend.RenderBenchmark(emitter,
            (IrArrayLiteralBase)new IrObjectConverter(null, emitter.Lookup.ClrRecords).Capture(queries.Keys, queries.Keys.GetType(), emitter.Lookup.Lookup.Program.TextEncoding))));
    }

    protected override async Task BuildProgramAsync(string source, string id, CancellationToken token)
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(Path.Combine(_directory, id + backend.Extension), source, token).ConfigureAwait(false);
        await using DockerHarness docker = new DockerHarness(manager);
        await docker.BuildAsync(backend, _directory, id, true, token).ConfigureAwait(false);
    }

    protected override async Task<ProcessResult> RunProgramAsync(string id, string arguments, CancellationToken token)
    {
        await using DockerHarness docker = new DockerHarness(manager);
        ProcessResult result = await docker.RunAsync(backend, _directory, id, arguments, token).ConfigureAwait(false);
        if (result.ExitCode != 0)
            throw new InvalidOperationException($"Benchmark failed ({result.ExitCode}): {result.StandardError}");

        return result;
    }
}