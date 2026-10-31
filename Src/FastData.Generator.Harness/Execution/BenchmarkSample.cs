namespace Genbox.FastData.Generator.Harness.Execution;

internal sealed record BenchmarkSample(double OverheadNs, double ElapsedNs, long Found);