using Genbox.FastData.Library.Import.Config;
using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Library.Import.Benchmarks;

[MemoryDiagnoser]
public class LongLineBenchmarks
{
    private DataLoaderConfig _config = null!;
    private byte[] _input = null!;

    [Params(1024, 1024 * 1024, 8 * 1024 * 1024)]
    public int LineLength { get; set; }

    [Params(4096, 65536)]
    public int BufferSize { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _input = new byte[LineLength + 1];
        Array.Fill(_input, (byte)'x');
        _input[^1] = (byte)'\n';
        _config = new DataLoaderConfig { BufferSize = BufferSize, MinimumReadSize = BufferSize };
    }

    [Benchmark]
    public async Task<DataLoaderResult> ReadLinesAsync()
    {
        await using MemoryStream stream = new MemoryStream(_input, false);
        return await DataLoader.ReadLinesAsync(stream, static (_, _) => {}, _config, CancellationToken.None).ConfigureAwait(false);
    }
}