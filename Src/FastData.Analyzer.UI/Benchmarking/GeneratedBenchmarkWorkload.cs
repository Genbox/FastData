namespace Genbox.FastData.Analyzer.UI.Benchmarking;

internal sealed record GeneratedBenchmarkWorkload(Array? Queries, bool[] ExpectedHits, string? UnavailableReason = null)
{
    public int HitCount { get; } = ExpectedHits.Count(static value => value);

    internal static GeneratedBenchmarkWorkload Available(Array queries, bool[] expectedHits) => new GeneratedBenchmarkWorkload(queries, expectedHits);
    internal static GeneratedBenchmarkWorkload Unavailable(string reason) => new GeneratedBenchmarkWorkload(null, [], reason);
}