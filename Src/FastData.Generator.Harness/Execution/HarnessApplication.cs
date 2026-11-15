using System.IO.Enumeration;

namespace Genbox.FastData.Generator.Harness.Execution;

/// <summary>Builds and executes generated IR benchmark programs with fixed sample counts, for diagnostics.</summary>
internal static class HarnessApplication
{
    /// <summary>Generates and runs the selected cases, returning zero when all succeed.</summary>
    public static async Task<int> RunAsync(string[] args, params HarnessBackend[] backends)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(backends);

        if (args.Contains("--help", StringComparer.Ordinal))
        {
            Console.WriteLine($"--language {string.Join(',', backends.Select(x => x.Name))} --filter <glob> --list --emit-only --output <directory>");
            Console.WriteLine("--size 1000 --key-length-size 128 --workload hit|miss|mixed --target-ms 100 --warmups 3 --samples 10 [--invocations N]");

            return 0;
        }

        HarnessOptions options = HarnessOptions.Parse(args);
        HarnessBackend[] selected = SelectBackends(options.Languages, backends);

        HarnessCase[] cases = CaseCatalog.Benchmarks(options.Size, options.KeyLengthSize, options.Workload).Where(x => FileSystemName.MatchesSimpleExpression(options.Filter, x.Name)).ToArray();
        if (cases.Length == 0)
            throw new ArgumentException("No cases match the filter.", nameof(args));

        if (options.List)
        {
            foreach (HarnessCase item in cases)
                Console.WriteLine(item.Name);

            return 0;
        }

        Directory.CreateDirectory(options.Output);
        Console.WriteLine("Artifacts: " + options.Output);
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) =>
        {
            e.Cancel = true;
            cancellation.Cancel();
        };

        Console.CancelKeyPress += cancel;
        int failed = 0;
        int completed = 0;
        await using DockerHarness docker = new DockerHarness();

        try
        {
            foreach (HarnessBackend backend in selected)
            {
                string language = backend.Name;
                string directory = Path.Combine(options.Output, language);
                Directory.CreateDirectory(directory);

                for (int index = 0; index < cases.Length; index++)
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    HarnessCase item = cases[index];
                    string id = "case" + index;

                    try
                    {
                        await HarnessExecution.RunAsync(docker, backend, item, directory, id, true, options, cancellation.Token);
                        completed++;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException || !cancellation.IsCancellationRequested)
                    {
                        failed++;
                        await Console.Error.WriteLineAsync($"FAIL {language} {item.Name}: {ex.Message}");
                        await File.WriteAllTextAsync(Path.Combine(directory, id + ".error.log"), ex.ToString(), cancellation.Token);
                    }
                }
            }
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
        }

        Console.WriteLine($"Completed: {completed}; failed: {failed}.");
        return failed == 0 ? 0 : 1;
    }

    // No --language selects every backend; otherwise names match case-insensitively, in the order given.
    private static HarnessBackend[] SelectBackends(string[] languages, HarnessBackend[] backends)
    {
        if (languages.Length == 0)
            return backends;

        return languages.Select(name => backends.FirstOrDefault(backend => string.Equals(backend.Name, name, StringComparison.OrdinalIgnoreCase))
                                        ?? throw new FormatException($"Unknown language '{name}'.")).ToArray();
    }
}