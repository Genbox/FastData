using System.Buffers;
using System.Numerics;
using Genbox.FastData.Library.Import.Benchmarks.Code;

namespace Genbox.FastData.Library.Import.Benchmarks;

[MemoryDiagnoser]
public class FloatingPointValueParserBenchmarks
{
    private const int ValueCount = 1024;
    private ReadOnlySequence<byte>[] _double = null!;
    private ReadOnlySequence<byte>[] _single = null!;

    [Params(false, true)]
    public bool Segmented { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _single = BenchmarkSequences.Create(FloatingPointBenchmarkData.CreateValues<float>(ValueCount), Segmented);
        _double = BenchmarkSequences.Create(FloatingPointBenchmarkData.CreateValues<double>(ValueCount), Segmented);
    }

    [Benchmark(OperationsPerInvoke = ValueCount)]
    public float Single() => Sum<float>(_single);

    [Benchmark(OperationsPerInvoke = ValueCount)]
    public double Double() => Sum<double>(_double);

    private static T Sum<T>(ReadOnlySequence<byte>[] lines) where T : IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (int i = 0; i < lines.Length; i++)
            sum += ValueParser.Parse<T>(lines[i], i + 1);

        return sum;
    }
}