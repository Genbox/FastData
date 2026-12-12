using Genbox.FastData.Enums;
using Genbox.FastData.Internal.Analysis;
using Genbox.FastData.Internal.Structures;

namespace Genbox.FastData.Benchmarks;

[MemoryDiagnoser]
public class StringPolicyBenchmarks
{
    private string[] _keys = null!;

    [Params(GeneratorEncoding.AsciiBytes, GeneratorEncoding.Utf8Bytes, GeneratorEncoding.Utf16Bytes, GeneratorEncoding.Utf16CodeUnits)]
    public GeneratorEncoding Encoding { get; set; }

    [Params(false, true)]
    public bool IgnoreCase { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _keys = new string[256];
        for (int i = 0; i < _keys.Length; i++)
            _keys[i] = new string((char)('A' + (i % 26)), 1 + i);
    }

    [Benchmark]
    public object Analyze() => KeyAnalyzer.GetStringProperties(_keys, IgnoreCase, Encoding, token: CancellationToken.None);

    [Benchmark]
    public object KeyLengths() => new KeyLengthStructure<int>(1, 512, Encoding).Create(_keys, ReadOnlyMemory<int>.Empty);
}