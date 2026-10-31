using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Genbox.FastData.Generator.Harness.Execution;

/// <summary>Generates, compiles, and runs one harness case in its backend's container.</summary>
internal static class HarnessExecution
{
    private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { WriteIndented = true };

    /// <summary>Returns the test program's result, or null for benchmarks and emit-only runs.</summary>
    public static async Task<ProcessResult?> RunAsync(DockerHarness docker, HarnessBackend backend, HarnessCase item, string directory, string id, bool benchmark, HarnessOptions options, CancellationToken cancellationToken)
    {
        string language = backend.Name;
        GeneratedHarness generated = item.Generate(backend, benchmark, options.Workload);
        string source = generated.Source.TrimEnd();
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, id + backend.Extension), source, cancellationToken);

        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));
        await SaveAsync(new
        {
            Case = item.Name,
            Language = language,
            backend.Image,
            benchmark,
            Workload = options.Workload.ToString().ToLowerInvariant(),
            SourceHash = hash,
            generated.QueryCount,
            generated.HitsPerCycle
        }, "manifest");

        if (options.EmitOnly)
            return null;

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        await docker.BuildAsync(backend, directory, id, benchmark, timeout.Token);

        if (benchmark)
        {
            (long invocations, BenchmarkSample[] samples) = await BenchmarkMeasurement.RunAsync(docker, backend, directory, id, generated, options, timeout.Token);
            double mean = samples.Average(sample => sample.ElapsedNs / invocations);
            double overhead = samples.Average(sample => sample.OverheadNs / invocations);
            await SaveAsync(new { Case = item.Name, Language = language, Invocations = invocations, MeanNs = mean, BaselineNs = overhead, Samples = samples }, "results");
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{language} {item.Name}: {mean:F3} ns/op; baseline {overhead:F3} ns/op"));
            return null;
        }

        // The test program's exit code is the first failed HarnessCheck.
        return await docker.RunAsync(backend, directory, id, "", timeout.Token);

        async Task SaveAsync<T>(T data, string suffix)
        {
            string json = JsonSerializer.Serialize(data, JsonOptions);
            await File.WriteAllTextAsync(Path.Combine(directory, id + "." + suffix + ".json"), json, cancellationToken);
        }
    }
}