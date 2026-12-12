using Genbox.FastData.Library.Benchmarking;

namespace Genbox.FastData.Analyzer.UI.Benchmarking;

/// <summary>A measured plan, or the reason the workload could not be measured.</summary>
internal sealed record BenchmarkResult(BenchmarkPlanResult Plan, BenchmarkWorkloadKind Workload, int WorkloadHitCount, BenchmarkExecutionResult? Execution, string? UnavailableReason = null)
{
    public int OutsideDomainMissCount { get; init; }
    public bool IsAvailable => Execution != null;
    public bool IsApproximate => Plan.IsApproximate;
}