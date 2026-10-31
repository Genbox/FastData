namespace Genbox.FastData.Library.Benchmarking;

internal sealed record BenchmarkExecutionRequest(string Source, string LookupTypeName, Array Queries, bool[] ExpectedHits, bool AllowFalsePositives, BenchmarkRunSettings Settings, BenchmarkHashTarget? HashTarget = null, Array? HashQueries = null);