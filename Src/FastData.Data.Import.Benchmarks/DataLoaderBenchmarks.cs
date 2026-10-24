using System.Buffers;
using Genbox.FastData.Data.Import.Benchmarks.Code;
using Genbox.FastData.Data.Import.Config;
using Genbox.FastData.Data.Import.Enums;
using Genbox.FastData.Data.Import.Models;

namespace Genbox.FastData.Data.Import.Benchmarks;

[MemoryDiagnoser]
public class DataLoaderBenchmarks
{
    private readonly DataLoaderConfig _config = new DataLoaderConfig();
    private Action<ReadOnlySequence<byte>, long> _handler = null!;
    private byte[] _input = null!;
    private long[] _values = null!;

    [Params(1024, 65536)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _input = BenchmarkData.CreateUtf8Text(StorageType.Int64, Count);
        _values = new long[Count];
        _handler = (line, lineNumber) => _values[(int)lineNumber - 1] = ValueParser.Parse<long>(line, lineNumber);
    }

    [Benchmark]
    public async Task<DataLoaderResult> ReadLinesAsync()
    {
        await using MemoryStream stream = new MemoryStream(_input, false);
        return await DataLoader.ReadLinesAsync(stream, static (_, _) => {}, _config, CancellationToken.None).ConfigureAwait(false);
    }

    [Benchmark]
    public async Task<DataLoaderResult> ReadInt64ValuesAsync()
    {
        await using MemoryStream stream = new MemoryStream(_input, false);
        return await DataLoader.ReadLinesAsync(stream, _handler, _config, CancellationToken.None).ConfigureAwait(false);
    }
}