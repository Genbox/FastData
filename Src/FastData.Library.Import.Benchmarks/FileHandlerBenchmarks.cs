using System.Text;
using Genbox.FastData.Library.Import.Benchmarks.Code;
using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Library.Import.Benchmarks;

[MemoryDiagnoser]
public class FileHandlerBenchmarks
{
    private readonly byte[] _buffer = new byte[65536];
    private byte[] _input = null!;

    [Params(TextEncoding.Utf8, TextEncoding.Utf16LittleEndian, TextEncoding.Utf32LittleEndian)]
    public TextEncoding SourceEncoding { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        Encoding encoding = SourceEncoding switch
        {
            TextEncoding.Utf8 => new UTF8Encoding(true, true),
            TextEncoding.Utf16LittleEndian => new UnicodeEncoding(false, true, true),
            TextEncoding.Utf32LittleEndian => new UTF32Encoding(false, true, true),
            _ => throw new InvalidOperationException("Unsupported source encoding.")
        };

        byte[] preamble = encoding.GetPreamble();
        byte[] content = encoding.GetBytes(BenchmarkData.CreateText(StorageType.String, 65536));
        _input = new byte[preamble.Length + content.Length];
        preamble.CopyTo(_input, 0);
        content.CopyTo(_input, preamble.Length);
    }

    [Benchmark]
    public async Task<long> TranscodeToUtf8Async()
    {
        await using MemoryStream source = new MemoryStream(_input, false);
        await using Stream stream = FileHandler.TranscodeToUTF8(source, out _);
        long length = 0;

        int bytesRead;
        while ((bytesRead = await stream.ReadAsync(_buffer, CancellationToken.None).ConfigureAwait(false)) != 0)
            length += bytesRead;

        return length;
    }
}