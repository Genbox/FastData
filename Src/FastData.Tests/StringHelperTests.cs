using System.Text;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Helpers;

namespace Genbox.FastData.Tests;

public class StringHelperTests
{
    [Fact]
    public void GetBytesFunc_SupportedEncodings_ReturnsEncodingBytes()
    {
        const string value = "A\u00E9\uD83D\uDE00\uD800";

        byte[] ascii = StringHelper.GetBytesFunc(GeneratorEncoding.AsciiBytes)(value);
        Assert.Equal(Encoding.ASCII.GetBytes(value), ascii);

        byte[] utf8 = StringHelper.GetBytesFunc(GeneratorEncoding.Utf8Bytes)(value);
        Assert.Equal(Encoding.UTF8.GetBytes(value), utf8);

        byte[] utf16 = StringHelper.GetBytesFunc(GeneratorEncoding.Utf16Bytes)(value);
        Assert.Equal(Encoding.Unicode.GetBytes(value), utf16);

        byte[] codeUnits = StringHelper.GetBytesFunc(GeneratorEncoding.Utf16CodeUnits)(value);
        Assert.Equal(new byte[] { 0x41, 0x00, 0xE9, 0x00, 0x3D, 0xD8, 0x00, 0xDE, 0x00, 0xD8 }, codeUnits);
    }

    [Fact]
    public void GetLengthFunc_SupportedEncodings_ReturnsEncodingLength()
    {
        const string value = "a\u0101";

        Assert.Equal(Encoding.ASCII.GetByteCount(value), StringHelper.GetLengthFunc(GeneratorEncoding.AsciiBytes)(value));
        Assert.Equal(Encoding.UTF8.GetByteCount(value), StringHelper.GetLengthFunc(GeneratorEncoding.Utf8Bytes)(value));
        Assert.Equal(Encoding.Unicode.GetByteCount(value), StringHelper.GetLengthFunc(GeneratorEncoding.Utf16Bytes)(value));
        Assert.Equal(value.Length, StringHelper.GetLengthFunc(GeneratorEncoding.Utf16CodeUnits)(value));
    }

    [Fact]
    public void GetSize_SupportedEncodings_ReturnsByteWidth()
    {
        Assert.Equal(1, StringHelper.GetSize(GeneratorEncoding.AsciiBytes));
        Assert.Equal(1, StringHelper.GetSize(GeneratorEncoding.Utf8Bytes));
        Assert.Equal(2, StringHelper.GetSize(GeneratorEncoding.Utf16Bytes));
        Assert.Equal(2, StringHelper.GetSize(GeneratorEncoding.Utf16CodeUnits));
    }

    [Fact]
    public void StringHelper_UnknownEncoding_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => StringHelper.GetLengthFunc(GeneratorEncoding.Unknown));
        Assert.Throws<InvalidOperationException>(() => StringHelper.GetBytesFunc(GeneratorEncoding.Unknown));
        Assert.Throws<InvalidOperationException>(() => StringHelper.GetSize(GeneratorEncoding.Unknown));
    }
}