using System.Text;
using Genbox.FastData.Library.Import.Enums;
using static Genbox.FastData.Library.Import.Tests.Code.TestData;

namespace Genbox.FastData.Library.Import.Tests;

public class FileHandlerTests
{
    [Theory]
    [InlineData("01020304", TextEncoding.Utf8, 0)]
    [InlineData("01", TextEncoding.Utf8, 0)]
    public void DetectPreamble_NoPreamble_ReturnsUtf8AndRestoresPosition(string hex, TextEncoding expected, long expectedPosition)
    {
        using MemoryStream stream = new MemoryStream(Convert.FromHexString(hex));

        TextEncoding actual = FileHandler.DetectPreamble(stream);

        Assert.Equal(expected, actual);
        Assert.Equal(expectedPosition, stream.Position);
    }

    [Theory]
    [InlineData(TextEncoding.Utf8, true)]
    [InlineData(TextEncoding.Utf8, false)]
    [InlineData(TextEncoding.Utf16LittleEndian, true)]
    [InlineData(TextEncoding.Utf16BigEndian, true)]
    [InlineData(TextEncoding.Utf32LittleEndian, true)]
    [InlineData(TextEncoding.Utf32BigEndian, true)]
    public async Task TranscodeToUTF8_SupportedEncoding_ReturnsUtf8Contents(TextEncoding textEncoding, bool includePreamble)
    {
        const string Contents = "alpha \U0001f600 \U00010437 omega";
        await using MemoryStream source = new MemoryStream(Encode(Contents, GetEncoding(textEncoding, includePreamble)));
        await using Stream stream = FileHandler.TranscodeToUTF8(source, out TextEncoding detectedEncoding);

        await using MemoryStream output = new MemoryStream();
        await stream.CopyToAsync(output, TestContext.Current.CancellationToken);

        Assert.Equal(textEncoding, detectedEncoding);
        Assert.Equal(Encoding.UTF8.GetBytes(Contents), output.ToArray());
    }
}