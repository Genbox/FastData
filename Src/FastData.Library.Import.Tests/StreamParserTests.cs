using Genbox.FastData.Library.Import.Config;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Models;
using static Genbox.FastData.Library.Import.Tests.Code.ParserResultAssertions;
using static Genbox.FastData.Library.Import.Tests.Code.TestData;

namespace Genbox.FastData.Library.Import.Tests;

public class StreamParserTests
{
    private static readonly int[] ChunkSizes = [2, 3, 7, 15, 16, 17, 31, 32, 33, 63, 64, 65];

    [Fact]
    public async Task ParseAsync_ValuesSplitAcrossBuffers_MatchesSingleByteReads()
    {
        string[] documents =
        [
            "+128\n-1\n255\n",
            "1.25e-10\r\n2.0\r\n0.5",
            "18446744073709551616\n1.0\n",
            "1\n+\n2\n3",
            "000000000000000000000000127\n",
            "1\ntext\n18446744073709551616\n",
            "café\r\n東京\n",
            "1\r2\r\nlast"
        ];

        foreach (string document in documents)
        {
            ParserResult singleByteReads = await ParseAsync(document, new ParserConfig { BufferSize = 1 });

            foreach (int bufferSize in ChunkSizes)
                Assert.Equal(singleByteReads, await ParseAsync(document, new ParserConfig { BufferSize = bufferSize }));
        }
    }

    [Fact]
    public async Task ParseAsync_AdvancedStreamPosition_StartsAtCurrentPosition()
    {
        await using MemoryStream stream = CreateStream("invalid\n128\n");
        stream.Position = "invalid\n"u8.Length;

        ParserResult result = await StreamParser.ParseAsync(stream, token: TestContext.Current.CancellationToken);

        AssertSuccess(result, StorageType.Byte, 1);
    }

    private static async ValueTask<ParserResult> ParseAsync(string contents, ParserConfig config)
    {
        await using MemoryStream stream = CreateStream(contents);
        return await StreamParser.ParseAsync(stream, config, TestContext.Current.CancellationToken);
    }
}