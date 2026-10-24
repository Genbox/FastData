using Genbox.FastData.Data.Import.Benchmarks.Code;
using Genbox.FastData.Data.Import.Config;
using Genbox.FastData.Data.Import.Enums;
using Genbox.FastData.Data.Import.Models;

namespace Genbox.FastData.Data.Import.Benchmarks;

[MemoryDiagnoser]
public class StreamParserBenchmarks
{
    private ParserConfig _config = null!;
    private byte[] _input = null!;

    [Params(1024, 65536)]
    public int Count { get; set; }

    [Params(4096, 65536)]
    public int BufferSize { get; set; }

    [Params(StorageType.Int64, StorageType.UInt64, StorageType.Double, StorageType.String)]
    public StorageType Kind { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _input = BenchmarkData.CreateUtf8Text(Kind, Count);
        _config = new ParserConfig { BufferSize = BufferSize };
    }

    [Benchmark]
    public async Task<ParserResult> ClassifyAsync()
    {
        await using MemoryStream stream = new MemoryStream(_input, false);
        return await StreamParser.ParseAsync(stream, _config, CancellationToken.None).ConfigureAwait(false);
    }
}