namespace Genbox.FastData.Library.Benchmarking;

internal delegate long BenchmarkLoop<in T>(T[] queries, int repetitions, CancellationToken token);