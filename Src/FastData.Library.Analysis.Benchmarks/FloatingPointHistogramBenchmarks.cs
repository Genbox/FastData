using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Library.Analysis.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Analysis.Normalization;
using Genbox.FastData.Library.TestData;

namespace Genbox.FastData.Library.Analysis.Benchmarks;

[MemoryDiagnoser]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "BenchmarkDotNet uses the public type from generated benchmark runners.")]
public class FloatingPointHistogramBenchmarks
{
    private double[] _values = null!;

    [Params(10_000, 1_000_000)]
    public int ValueCount { get; set; }

    [Params(16, 128, 1_024)]
    public int BucketCount { get; set; }

    [GlobalSetup]
    public void Setup() => _values = DataGenerator.GenerateLinear<double>(ValueCount);

    [Benchmark]
    public double AccumulateFloatingPoint()
    {
        EqualRangeBucketAccumulator accumulator = new EqualRangeBucketAccumulator(BucketCount);
        FloatNormalizationContext normalizer = new FloatNormalizationContext(_values[0], _values[^1]);
        accumulator.AccumulateSortedFloatingPointValues(_values, in normalizer, CancellationToken.None);
        return accumulator.Snapshot().Entropy;
    }
}