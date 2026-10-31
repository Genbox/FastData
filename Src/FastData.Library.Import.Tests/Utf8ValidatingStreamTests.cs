using System.Text;
using Genbox.FastData.Library.Import.Internal;

namespace Genbox.FastData.Library.Import.Tests;

public class Utf8ValidatingStreamTests
{
    // One-, two-, three-, and four-byte sequences, so small buffers split every kind of sequence.
    private const string MixedText = "aé€\U0001F600b\néé\U0001F600€z\n";

    [Fact]
    public async Task ReadAsync_ReturnsInputUnchangedForEveryBufferSplit()
    {
        byte[] expected = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(MixedText, 20)));

        for (int internalSize = 4; internalSize <= 9; internalSize++)
        {
            for (int readSize = 1; readSize <= 9; readSize++)
            {
                await using MemoryStream source = new MemoryStream(expected);
                await using Utf8ValidatingStream stream = new Utf8ValidatingStream(source, internalSize);
                Assert.Equal(expected, await ReadAllAsync(stream, readSize));
            }
        }
    }

    private static async Task<byte[]> ReadAllAsync(Stream stream, int readSize)
    {
        await using MemoryStream output = new MemoryStream();
        byte[] buffer = new byte[readSize];
        int read;

        while ((read = await stream.ReadAsync(buffer, TestContext.Current.CancellationToken)) > 0)
            await output.WriteAsync(buffer.AsMemory(0, read), TestContext.Current.CancellationToken);

        return output.ToArray();
    }
}