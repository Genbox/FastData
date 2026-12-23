using System.ComponentModel.DataAnnotations;
using System.Text;
using Genbox.FastData.Library.Import.Config;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Models;
using static Genbox.FastData.Library.Import.Tests.Code.TestData;

namespace Genbox.FastData.Library.Import.Tests;

public class DataLoaderTests
{
    [Fact]
    public async Task ReadLinesAsync_ZeroBufferSize_ThrowsValidationException()
    {
        await using MemoryStream stream = CreateStream("a\n");
        DataLoaderConfig config = new DataLoaderConfig { BufferSize = 0 };

        await Assert.ThrowsAsync<ValidationException>(async () => await DataLoader.ReadLinesAsync(stream, static (_, _) => {}, config, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(4097, 3)]
    [InlineData(1024 * 1024, 4096)]
    [InlineData(8 * 1024 * 1024, 65536)]
    public async Task ReadLinesAsync_LongLineInSmallChunks_ReturnsEveryLine(int lineLength, int chunkSize)
    {
        string longLine = new string('x', lineLength);
        await using ChunkedReadStream stream = new ChunkedReadStream(Encoding.UTF8.GetBytes($"{longLine}\r\nnext\r\nfinal\r"), chunkSize);
        List<(long LineNumber, string Text)> lines = new List<(long LineNumber, string Text)>();

        await DataLoader.ReadLinesAsync(stream, (line, lineNumber) => lines.Add((lineNumber, Decode(line))), new DataLoaderConfig(), TestContext.Current.CancellationToken);

        Assert.Equal([(1, longLine), (2, "next"), (3, "final")], lines);
    }

    [Fact]
    public async Task ReadLinesAsync_MinimumReadSizeAboveBufferSize_ThrowsValidationException()
    {
        await using MemoryStream stream = CreateStream("a\n");
        DataLoaderConfig config = new DataLoaderConfig { BufferSize = 1024, MinimumReadSize = 2048 };

        await Assert.ThrowsAsync<ValidationException>(async () => await DataLoader.ReadLinesAsync(stream, static (_, _) => {}, config, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReadLinesAsync_EmptyLinesBetweenValues_ReturnsPhysicalLineAndValueCounts()
    {
        await using MemoryStream stream = CreateStream("\nalpha\n\r\nbeta");
        List<(long LineNumber, string Text)> lines = new List<(long LineNumber, string Text)>();

        DataLoaderResult result = await DataLoader.ReadLinesAsync(stream, (line, lineNumber) => lines.Add((lineNumber, Decode(line))), new DataLoaderConfig(), TestContext.Current.CancellationToken);

        Assert.Equal([(2, "alpha"), (4, "beta")], lines);
        Assert.Equal(4, result.PhysicalLineCount);
        Assert.Equal(2, result.ValueCount);
    }

    [Theory]
    [InlineData(1, "12", "34", StorageType.Byte)]
    [InlineData(4096, "12", "34", StorageType.Byte)]
    [InlineData(1, "alpha#beta", "last", StorageType.String)]
    [InlineData(4096, "alpha#beta", "last", StorageType.String)]
    public async Task ReadLinesAsync_CommentsAndEmptyLines_SkipsThemLikeStreamParser(int chunkSize, string first, string second, StorageType storageType)
    {
        string contents = $"# {new string('x', 4096)}\r\n\n{first}\n# comment\n\r\n{second}\n# final";
        await using ChunkedReadStream stream = new ChunkedReadStream(Encoding.UTF8.GetBytes(contents), chunkSize);
        List<(long LineNumber, string Text)> lines = new List<(long LineNumber, string Text)>();

        DataLoaderResult result = await DataLoader.ReadLinesAsync(stream, (line, lineNumber) => lines.Add((lineNumber, Decode(line))), new DataLoaderConfig(), TestContext.Current.CancellationToken);

        Assert.Equal([(3, first), (6, second)], lines);
        Assert.Equal(7, result.PhysicalLineCount);
        Assert.Equal(2, result.ValueCount);

        stream.Position = 0;
        ParserResult scan = await StreamParser.ParseAsync(stream, token: TestContext.Current.CancellationToken);
        Assert.Equal(ParserStatus.Success, scan.Status);
        Assert.Equal(storageType, scan.StorageType);
        Assert.Equal(result.PhysicalLineCount, scan.PhysicalLineCount);
        Assert.Equal(result.ValueCount, scan.ValueCount);
    }

    [Fact]
    public async Task ReadLinesAsync_LineAboveMaximumLength_ThrowsInvalidDataException()
    {
        await using MemoryStream stream = CreateStream("abcd\r\nabcde\n");
        DataLoaderConfig config = new DataLoaderConfig { MaximumLineLength = 4 };

        InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(async () => await DataLoader.ReadLinesAsync(stream, static (_, _) => {}, config, TestContext.Current.CancellationToken));

        Assert.StartsWith("Line 2 ", exception.Message, StringComparison.Ordinal);
    }

    private sealed class ChunkedReadStream(byte[] contents, int maxChunkSize) : MemoryStream(contents, false)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            await Task.Yield();
            return await base.ReadAsync(buffer[..Math.Min(buffer.Length, maxChunkSize)], token);
        }
    }
}