using System.Buffers;
using System.Text;
using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Library.Import.Tests.Code;

internal static class TestData
{
    internal static MemoryStream CreateStream(string contents) => new MemoryStream(Encoding.UTF8.GetBytes(contents), false);

    internal static string Decode(ReadOnlySequence<byte> line) => Encoding.UTF8.GetString(line.ToArray());

    internal static byte[] Encode(string contents, Encoding encoding)
    {
        byte[] preamble = encoding.GetPreamble();
        byte[] bytes = new byte[preamble.Length + encoding.GetByteCount(contents)];
        preamble.CopyTo(bytes, 0);
        encoding.GetBytes(contents, bytes.AsSpan(preamble.Length));
        return bytes;
    }

    internal static Encoding GetEncoding(TextEncoding encoding, bool includePreamble) => encoding switch
    {
        TextEncoding.Utf8 => new UTF8Encoding(includePreamble, true),
        TextEncoding.Utf16LittleEndian => new UnicodeEncoding(false, includePreamble, true),
        TextEncoding.Utf16BigEndian => new UnicodeEncoding(true, includePreamble, true),
        TextEncoding.Utf32LittleEndian => new UTF32Encoding(false, includePreamble, true),
        TextEncoding.Utf32BigEndian => new UTF32Encoding(true, includePreamble, true),
        _ => throw new ArgumentOutOfRangeException(nameof(encoding))
    };
}