using System.CommandLine;
using System.Text;
using Genbox.FastData.Generator.Harness.Benchmarks.Catalog;
using Genbox.FastData.Generator.Harness.Benchmarks.Configuration;
using Genbox.FastData.Generator.Harness.Execution;

namespace Genbox.FastData.Generator.Harness.Benchmarks;

/// <summary>Runs the adaptive benchmark controller, or the fixed-sample diagnostic runner when its options are present.</summary>
internal static class BenchmarkEntryPoint
{
    private static readonly string[] DiagnosticOptions = ["--emit-only", "--list", "--invocations", "--samples", "--warmups", "--size", "--key-length-size", "--output"];

    public static async Task<int> RunAsync(string[] args, HarnessBackend[] backends)
    {
        Console.OutputEncoding = Encoding.UTF8;

        if (args.Any(argument => DiagnosticOptions.Contains(argument, StringComparer.Ordinal)))
            return await HarnessApplication.RunAsync(args, backends);

        BenchmarkCatalog catalog = new BenchmarkCatalog(backends.Where(static backend => backend.Benchmarked).ToArray());
        Application application = new Application(catalog);
        RootCommand rootCommand = new CommandLine(catalog.LanguageNames).CreateRootCommand(application.RunAsync);

        try
        {
            ParseResult parseResult = rootCommand.Parse(args, new ParserConfiguration());
            InvocationConfiguration invocationConfig = new InvocationConfiguration { EnableDefaultExceptionHandler = false };
            return await parseResult.InvokeAsync(invocationConfig, CancellationToken.None);
        }
        catch (Exception ex)
        {
            ConsoleOutput.WriteError("An error happened: " + ex.Message);
            return 1;
        }
    }
}