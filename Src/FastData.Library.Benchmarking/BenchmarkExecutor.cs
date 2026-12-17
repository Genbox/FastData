using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Genbox.FastData.Library.Benchmarking;

internal static class BenchmarkExecutor
{
    /// <summary>Compiles (or reuses from <paramref name="cache" />) and measures the requested program.</summary>
    internal static BenchmarkExecutionResult Execute(BenchmarkExecutionRequest request, CompiledBenchmarkCache cache, CancellationToken token) => ArrayDispatch.Invoke(request.Queries, new Measurement(request, cache, token));

    [SuppressMessage("Minor Code Smell", "S3398:\"private\" methods called only by inner classes should be moved to those classes", Justification = "Measure belongs with the sampling steps of the executor; the nested class only adapts it to the array dispatch.")]
    private static BenchmarkExecutionResult Measure<T>(BenchmarkExecutionRequest request, T[] queries, CompiledBenchmark<T> benchmark, CancellationToken token)
    {
        BenchmarkRunSettings settings = request.Settings;
        (int falsePositives, int falseNegatives) = benchmark.Validate(queries, request.ExpectedHits, token);

        if (falseNegatives != 0)
            throw new InvalidOperationException($"Generated {request.LookupTypeName} lookup produced {falseNegatives} false negatives.");

        if (!request.AllowFalsePositives && falsePositives != 0)
            throw new InvalidOperationException($"Generated {request.LookupTypeName} lookup produced {falsePositives} false positives.");

        int foundCount = request.ExpectedHits.Count(static hit => hit) + falsePositives;
        Samples lookup = Sample(queries, benchmark, benchmark.Run, settings, token, (found, repetitions) =>
        {
            if (found != (long)foundCount * repetitions)
                throw new InvalidOperationException($"Generated lookup found {found} values; expected {(long)foundCount * repetitions}.");
        });

        HashBenchmarkResult? hash = benchmark.Hash is {} compiledHash ? MeasureHash(benchmark, compiledHash, (T[])(request.HashQueries ?? queries), settings, token) : null;
        return new BenchmarkExecutionResult(queries.Length, foundCount, falsePositives, lookup.Baseline, lookup.Timing, lookup.CorrectedMedian, lookup.CorrectedMean, hash);
    }

    private static HashBenchmarkResult MeasureHash<T>(CompiledBenchmark<T> benchmark, BenchmarkLoop<T> hash, T[] queries, BenchmarkRunSettings settings, CancellationToken token)
    {
        Samples samples = Sample(queries, benchmark, hash, settings, token);
        return new HashBenchmarkResult(samples.Baseline, samples.Timing, samples.CorrectedMedian, queries.Length);
    }

    /// <summary>Warms up, then times <paramref name="run" /> against the baseline loop over the same queries.</summary>
    private static Samples Sample<T>(T[] queries, CompiledBenchmark<T> benchmark, BenchmarkLoop<T> run, BenchmarkRunSettings settings, CancellationToken token, Action<long, int>? check = null)
    {
        for (int i = 0; i < settings.WarmupCount; i++)
        {
            benchmark.Baseline(queries, 1, token);
            check?.Invoke(run(queries, 1, token), 1);
        }

        double[] baselines = new double[settings.SampleCount];
        double[] timings = new double[settings.SampleCount];
        double[] corrected = new double[settings.SampleCount];

        for (int i = 0; i < settings.SampleCount; i++)
        {
            long start = Stopwatch.GetTimestamp();
            benchmark.Baseline(queries, settings.IterationsPerSample, token);
            baselines[i] = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
            start = Stopwatch.GetTimestamp();
            long result = run(queries, settings.IterationsPerSample, token);
            timings[i] = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
            corrected[i] = Math.Max(0, timings[i] - baselines[i]);
            check?.Invoke(result, settings.IterationsPerSample);
        }

        token.ThrowIfCancellationRequested();
        long queriesPerSample = (long)queries.Length * settings.IterationsPerSample;
        return new Samples(CalculateStatistics(baselines, queriesPerSample), CalculateStatistics(timings, queriesPerSample), GetMedian(corrected) / queriesPerSample, corrected.Average() / queriesPerSample);
    }

    private static BenchmarkTimingStatistics CalculateStatistics(double[] samples, long queriesPerSample)
    {
        double mean = samples.Average();
        double variance = samples.Sum(sample => (sample - mean) * (sample - mean)) / samples.Length;
        return new BenchmarkTimingStatistics(GetMedian(samples), samples.Min(), samples.Max(), mean, Math.Sqrt(variance), samples.Length, queriesPerSample);
    }

    private static double GetMedian(double[] samples)
    {
        double[] ordered = samples.Order().ToArray();
        int middle = ordered.Length / 2;
        return ordered.Length % 2 == 0 ? (ordered[middle - 1] + ordered[middle]) / 2 : ordered[middle];
    }

    private readonly record struct Samples(BenchmarkTimingStatistics Baseline, BenchmarkTimingStatistics Timing, double CorrectedMedian, double CorrectedMean);

    private sealed class Measurement(BenchmarkExecutionRequest request, CompiledBenchmarkCache cache, CancellationToken token) : IArrayFunc<BenchmarkExecutionResult>
    {
        public BenchmarkExecutionResult Invoke<T>(T[] values) where T : notnull => Measure(request, values, cache.GetOrCompile<T>(request, token), token);
    }
}