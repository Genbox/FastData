using System.Runtime.Loader;

namespace Genbox.FastData.Library.Benchmarking;

internal delegate long BenchmarkLoop<in T>(T[] queries, int repetitions, CancellationToken token);

internal sealed class CompiledBenchmark<T>(AssemblyLoadContext loadContext, Func<T, bool> contains, BenchmarkLoop<T> run, BenchmarkLoop<T> baseline, BenchmarkLoop<T>? hash = null) : IDisposable
{
    internal BenchmarkLoop<T>? Hash => hash;

    public void Dispose() => loadContext.Unload();
    internal long Run(T[] queries, int repetitions, CancellationToken token) => run(queries, repetitions, token);
    internal long Baseline(T[] queries, int repetitions, CancellationToken token) => baseline(queries, repetitions, token);

    /// <summary>Counts false positives and false negatives against <paramref name="expected" />.</summary>
    internal (int FalsePositives, int FalseNegatives) Validate(T[] queries, bool[] expected, CancellationToken token)
    {
        int falsePositives = 0;
        int falseNegatives = 0;

        for (int i = 0; i < queries.Length; i++)
        {
            if ((i & 255) == 0)
                token.ThrowIfCancellationRequested();

            switch (contains(queries[i]))
            {
                case true when !expected[i]:
                    falsePositives++;
                    break;
                case false when expected[i]:
                    falseNegatives++;
                    break;
            }
        }

        return (falsePositives, falseNegatives);
    }
}