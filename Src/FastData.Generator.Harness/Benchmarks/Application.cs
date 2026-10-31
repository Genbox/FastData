using System.Globalization;
using Genbox.FastData.Generator.Harness.Benchmarks.Catalog;
using Genbox.FastData.Generator.Harness.Benchmarks.Configuration;
using Genbox.FastData.Generator.Harness.Benchmarks.Environment;
using Genbox.FastData.Generator.Harness.Benchmarks.Plotting;
using Genbox.FastData.Generator.Harness.Benchmarks.Results;
using Genbox.FastData.Generator.Harness.Execution;
using Genbox.FastData.Library.Testing.Helpers;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Generator.Harness.Benchmarks;

internal sealed class Application(BenchmarkCatalog catalog)
{
    public async Task<int> RunAsync(Settings settings, CancellationToken token)
    {
        ITestData[] structureBenchmarks = TestVectorHelper.GetBenchmarkData(settings.WarmupCount,
            settings.MinSampleCount,
            settings.MaxSampleCount,
            settings.TargetIterationTimeMs,
            settings.BenchmarkSize,
            settings.KeyLengthBenchmarkSize,
            settings.Workload,
            settings.MaxError).ToArray();

        ITestData[] earlyExitBenchmarks = TestVectorHelper.GetEarlyExitBenchmarkData(settings.WarmupCount,
            settings.MinSampleCount,
            settings.MaxSampleCount,
            settings.TargetIterationTimeMs,
            settings.BenchmarkSize,
            settings.Workload,
            settings.MaxError).ToArray();

        ITestData[] benchmarkData = structureBenchmarks.Concat(earlyExitBenchmarks).ToArray();
        ResultStore resultStore = new ResultStore(settings.ResultsDirectory);

        return settings.Mode switch
        {
            RunMode.DryRun => DryRun(benchmarkData, settings),
            RunMode.Plot => Plot(settings, resultStore, false),
            RunMode.IndividualPlot => Plot(settings, resultStore, true),
            RunMode.Run => await RunBenchmarksAsync(benchmarkData, settings, resultStore, token).ConfigureAwait(false),
            _ => throw new InvalidOperationException($"Unsupported benchmark mode '{settings.Mode}'.")
        };
    }

    private int DryRun(ITestData[] benchmarkData, Settings settings)
    {
        string[] names = catalog.GetMatchingNames(benchmarkData, settings);

        if (names.Length == 0)
            return WriteNoBenchmarksMatched(settings);

        foreach (string name in names)
            Console.WriteLine(name);

        return 0;
    }

    private static int Plot(Settings settings, ResultStore resultStore, bool individual)
    {
        History[] histories = BenchmarkCatalog.GetHistories(settings, resultStore).ToArray();

        if (histories.Length == 0)
        {
            ConsoleOutput.WriteError($"No benchmark results matched filter(s): {FormatFilters(settings)}");
            return 1;
        }

        Plotter plotter = new Plotter(settings.Plot);

        if (individual)
            plotter.PlotIndividual(histories);
        else
            plotter.PlotCombined(histories);

        return 0;
    }

    private async Task<int> RunBenchmarksAsync(ITestData[] benchmarkData, Settings settings, ResultStore resultStore, CancellationToken token)
    {
        Selection[] selections = catalog.Select(benchmarkData, settings);

        if (selections.Length == 0)
            return WriteNoBenchmarksMatched(settings);

        string? dockerAvailabilityError = await DockerManager.GetAvailabilityErrorAsync(token).ConfigureAwait(false);

        if (dockerAvailabilityError != null)
        {
            ConsoleOutput.WriteWarning(dockerAvailabilityError + " Start Docker and rerun the benchmark.");
            return 1;
        }

        CpuAssignment cpu = CpuAssignmentResolver.Resolve(settings);
        using RunEnvironment runEnvironment = RunEnvironment.Apply(settings.Environment, GetExtraRows(settings), cpu.Row);
        ThermalStabilization.Run(cpu.CpuSet, settings.Debug ? ConsoleOutput.WriteDebug : null);

        DockerManager dockerManager = new DockerManager(cpuSet: cpu.CpuSet);
        await using DockerManager dockerManagerScope = dockerManager;

        int failures = 0;

        foreach (Selection selection in selections)
        {
            BenchmarkBase harness = selection.Factory(dockerManager);

            if (settings.Debug)
                harness.DebugOutput = ConsoleOutput.WriteDebug;

            foreach (ITestData data in selection.Data)
            {
                string benchmarkName = BenchmarkCatalog.GetBenchmarkName(harness.Name, data);

                try
                {
                    ResultEntry? previousResult = await resultStore.ReadPreviousResultAsync(benchmarkName, token).ConfigureAwait(false);
                    BenchmarkResult result = await harness.RunAsync(data, token).ConfigureAwait(false);
                    ResultLine resultLine = new ResultLine(harness.Name,
                        data.Identifier,
                        result.Min,
                        result.Max,
                        result.Median,
                        previousResult?.Median,
                        result.Avg,
                        previousResult?.Avg,
                        result.Error,
                        result.StdDev,
                        result.Samples.Length,
                        result.OutlierCount);

                    ConsoleOutput.WriteBenchmarkResult(resultLine, settings.WarningThresholdPercent);

                    await resultStore.AppendResultAsync(benchmarkName, result, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failures++;
                    ConsoleOutput.WriteError($"Benchmark '{benchmarkName}' failed: {ex.Message}");
                }
            }
        }

        return failures == 0 ? 0 : 1;
    }

    private static (string Label, string Value)[] GetExtraRows(Settings settings)
    {
        List<(string Label, string Value)> rows =
        [
            ("Workload", $"Type: {settings.Workload}, Count: {settings.BenchmarkSize.ToString("N0", NumberFormatInfo.InvariantInfo)}, KeyLength: {settings.KeyLengthBenchmarkSize.ToString("N0", NumberFormatInfo.InvariantInfo)}"),
            ("Loop", $"Warmup: {settings.WarmupCount.ToString(NumberFormatInfo.InvariantInfo)}, Samples: {settings.MinSampleCount.ToString(NumberFormatInfo.InvariantInfo)}-{settings.MaxSampleCount.ToString(NumberFormatInfo.InvariantInfo)}, Target: {settings.TargetIterationTimeMs.ToString(NumberFormatInfo.InvariantInfo)}ms, MaxError: {settings.MaxError.ToString(NumberFormatInfo.InvariantInfo)}%")
        ];

        if (settings.Debug)
            rows.Add(("Debug", "Enabled"));

        return rows.ToArray();
    }

    private static int WriteNoBenchmarksMatched(Settings settings)
    {
        ConsoleOutput.WriteError($"No benchmarks matched filter(s): {FormatFilters(settings)}");
        return 1;
    }

    private static string FormatFilters(Settings settings) => string.Join(", ", settings.Filters);
}