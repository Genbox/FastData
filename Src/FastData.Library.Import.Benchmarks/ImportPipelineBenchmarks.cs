using Genbox.FastData.Library.Import.Benchmarks.Code;
using Genbox.FastData.Library.Import.Config;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Models;

namespace Genbox.FastData.Library.Import.Benchmarks;

/// <summary>Measures validation, classification, and typed loading without disk I/O.</summary>
[MemoryDiagnoser]
public class ImportPipelineBenchmarks
{
    private const int ValueCount = 65536;
    private readonly DataLoaderConfig _loaderConfig = new DataLoaderConfig { BufferSize = 65536, MinimumReadSize = 65536 };
    private readonly ParserConfig _parserConfig = new ParserConfig { BufferSize = 65536 };
    private byte[] _input = null!;

    [Params(StorageType.SByte, StorageType.Byte, StorageType.Int16, StorageType.UInt16, StorageType.Int32, StorageType.UInt32, StorageType.Int64, StorageType.UInt64, StorageType.Single, StorageType.Double, StorageType.String)]
    public StorageType Kind { get; set; }

    [GlobalSetup]
    public async Task SetupAsync()
    {
        _input = BenchmarkData.CreateUtf8Text(Kind, ValueCount);
        Array loaded = await ScanAndLoadAsync();

        if (loaded.Length != ValueCount)
            throw new InvalidOperationException("The import workload did not load every value.");
    }

    [Benchmark]
    public async Task<Array> ScanAndLoadAsync()
    {
        ParserResult scan;
        await using (MemoryStream source = new MemoryStream(_input, false))
        await using (Stream stream = FileHandler.TranscodeToUTF8(source, out _))
            scan = await StreamParser.ParseAsync(stream, _parserConfig, CancellationToken.None);

        if (scan.Status != ParserStatus.Success || scan.StorageType != Kind)
            throw new InvalidOperationException($"The import workload selected {scan.StorageType}: {scan.Status}.");

        return Kind switch
        {
            StorageType.SByte => await LoadAsync<sbyte>(),
            StorageType.Byte => await LoadAsync<byte>(),
            StorageType.Int16 => await LoadAsync<short>(),
            StorageType.UInt16 => await LoadAsync<ushort>(),
            StorageType.Int32 => await LoadAsync<int>(),
            StorageType.UInt32 => await LoadAsync<uint>(),
            StorageType.Int64 => await LoadAsync<long>(),
            StorageType.UInt64 => await LoadAsync<ulong>(),
            StorageType.Single => await LoadAsync<float>(),
            StorageType.Double => await LoadAsync<double>(),
            StorageType.String => await LoadAsync<string>(),
            _ => throw new InvalidOperationException($"Unsupported benchmark type {Kind}.")
        };
    }

    private async Task<T[]> LoadAsync<T>()
    {
        T[] values = GC.AllocateUninitializedArray<T>(ValueCount);
        int index = 0;
        await using MemoryStream source = new MemoryStream(_input, false);
        await using Stream stream = FileHandler.TranscodeToUTF8(source, out _);
        await DataLoader.ReadLinesAsync(stream, (line, lineNumber) => values[index++] = ValueParser.Parse<T>(line, lineNumber), _loaderConfig, CancellationToken.None);
        return index != ValueCount ? throw new InvalidOperationException("The import workload returned inconsistent counts.") : values;
    }
}