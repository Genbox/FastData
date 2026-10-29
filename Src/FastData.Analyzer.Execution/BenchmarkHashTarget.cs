namespace Genbox.FastData.Analyzer.Execution;

/// <summary>The generated static hash method to measure. String hashes also take the key length, scaled by <paramref name="LengthMultiplier" />.</summary>
internal sealed record BenchmarkHashTarget(string MethodName, int LengthMultiplier = 1);