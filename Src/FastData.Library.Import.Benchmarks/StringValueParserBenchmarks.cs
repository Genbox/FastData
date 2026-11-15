using System.Buffers;
using Genbox.FastData.Library.Import.Benchmarks.Code;
using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Library.Import.Benchmarks;

[MemoryDiagnoser]
public class StringValueParserBenchmarks
{
    private const int ValueCount = 1024;
    private ReadOnlySequence<byte>[] _text = null!;

    [Params(false, true)]
    public bool Segmented { get; set; }

    [GlobalSetup]
    public void Setup() => _text = BenchmarkSequences.Create(BenchmarkData.CreateValues(StorageType.String, ValueCount), Segmented);

    [Benchmark(OperationsPerInvoke = ValueCount)]
    public int String()
    {
        int length = 0;
        for (int i = 0; i < _text.Length; i++)
            length += ValueParser.Parse<string>(_text[i], i + 1).Length;

        return length;
    }
}