namespace Genbox.FastData.Config;

/// <summary>Provides common options for benchmark-based candidate selection.</summary>
public abstract record BenchmarkConfig
{
    /// <summary>Maximum relative slowdown allowed for a perfect hash before preferring a faster non-perfect hash.</summary>
    public double PerfectHashMaxSlowdownFactor { get; init; } = 0.25;
}