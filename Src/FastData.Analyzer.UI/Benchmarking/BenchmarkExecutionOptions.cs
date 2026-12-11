using System.ComponentModel.DataAnnotations;
using Genbox.FastData.Analyzer.UI.Settings;
using Genbox.FastData.Library.Benchmarking;

namespace Genbox.FastData.Analyzer.UI.Benchmarking;

internal sealed class BenchmarkExecutionOptions
{
    internal const string SectionName = "BenchmarkExecution";

    [Range(1, AnalyzerDefaults.MaximumBenchmarkTimeoutSeconds)]
    public int TimeoutSeconds { get; init; } = BenchmarkRunSettings.DefaultTimeoutSeconds;
}