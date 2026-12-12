using Genbox.FastData.Library.Benchmarking;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;

namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

internal sealed record RecommendationMeasurementDetails
{
    private const string NotAvailable = "Not available";

    internal RecommendationMeasurementDetails(BenchmarkResult? result, string? error)
    {
        Result = result;
        BenchmarkError = error ?? string.Empty;
        BenchmarkExecutionResult? execution = result?.Execution;
        BenchmarkTimingStatistics? timing = execution?.Timing;
        CorrectedTimingText = execution == null ? NotAvailable : FormatQueryTime(execution.CorrectedNanosecondsPerQuery);
        SampleCountText = FormatCount(timing?.SampleCount);
        QueryCountText = FormatCount(execution?.QueryCount);
        WorkloadHitRatioText = execution is { QueryCount: > 0 } ? (result!.WorkloadHitCount / (double)execution.QueryCount).ToInvariant("P1") : NotAvailable;

        TimingGroups =
        [
            new SummaryStatGroupViewModel("Time per query",
            [
                new SummaryStatViewModel("Median lookup", CorrectedTimingText, "Median lookup time per query across benchmark samples."),
                new SummaryStatViewModel("Average lookup", execution == null ? NotAvailable : FormatQueryTime(execution.AverageNanosecondsPerQuery), "Arithmetic average of lookup time per query across benchmark samples.")
            ]),
            new SummaryStatGroupViewModel("Sample duration",
            [
                new SummaryStatViewModel("Minimum", FormatSample(timing?.MinimumNanoseconds)),
                new SummaryStatViewModel("Maximum", FormatSample(timing?.MaximumNanoseconds)),
                new SummaryStatViewModel("Average", FormatSample(timing?.MeanNanoseconds), "Arithmetic average of the measured sample durations."),
                new SummaryStatViewModel("Standard deviation", FormatSample(timing?.StandardDeviationNanoseconds), "Variation in total sample duration. Each sample contains repeated runs of the workload.")
            ]),
            new SummaryStatGroupViewModel("Workload & correctness",
            [
                new SummaryStatViewModel("Queries", QueryCountText, "Number of queries in one pass through the workload."),
                new SummaryStatViewModel("Hit ratio", WorkloadHitRatioText),
                new SummaryStatViewModel("Outside-domain misses", FormatCount(result?.OutsideDomainMissCount), "Absent queries outside the observed numeric range or string lengths and alphabet. Early exits can reject these before probing the structure."),
                new SummaryStatViewModel("False positives", FormatCount(execution?.FalsePositiveCount))
            ])
        ];
    }

    internal static RecommendationMeasurementDetails Empty { get; } = new RecommendationMeasurementDetails(null, null);

    internal BenchmarkResult? Result { get; }
    public bool HasBenchmarkResult => Result != null;
    public bool HasTiming => Result is { IsAvailable: true };
    public bool HasBenchmarkError => BenchmarkError.Length > 0;
    public bool HasBenchmarkUnavailable => Result is { IsAvailable: false };
    public bool HasUnavailableOrError => HasBenchmarkError || HasBenchmarkUnavailable;
    public string BenchmarkError { get; }
    public string BenchmarkUnavailableText => HasBenchmarkUnavailable ? Result!.UnavailableReason ?? "This workload is unavailable." : string.Empty;

    public string BenchmarkStatusText => HasBenchmarkError
        ? "Error"
        : Result switch
        {
            { IsAvailable: false } => "Unavailable",
            { IsAvailable: true } => CorrectedTimingText,
            _ => "Not benchmarked"
        };


    public string BenchmarkActionText => (HasBenchmarkResult, HasBenchmarkError) switch
    {
        (true, _) => "Re-run",
        (false, true) => "Retry",
        _ => "Benchmark"
    };

    public IReadOnlyList<SummaryStatGroupViewModel> TimingGroups { get; }
    public string CorrectedTimingText { get; }
    public string SampleCountText { get; }
    public string QueryCountText { get; }
    public string WorkloadHitRatioText { get; }

    private static string FormatCount(int? value) => value?.ToInvariant("N0") ?? NotAvailable;

    private static string FormatSample(double? nanoseconds) => nanoseconds is {} value ? AnalyzerNumberFormat.FormatDuration(value) : NotAvailable;

    private static string FormatQueryTime(double nanoseconds) => double.IsFinite(nanoseconds) ? $"{AnalyzerNumberFormat.FormatDuration(nanoseconds)}/query" : NotAvailable;
}