using System.Buffers.Binary;
using System.Text;
using Genbox.FastData.Library.Import.Enums;
using Genbox.FastData.Library.Import.Internal;

namespace Genbox.FastData.Library.Import;

public static class FileHandler
{
    internal static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
    private static readonly UnicodeEncoding StrictUtf16LittleEndian = new UnicodeEncoding(false, false, true);
    private static readonly UnicodeEncoding StrictUtf16BigEndian = new UnicodeEncoding(true, false, true);
    private static readonly UTF32Encoding StrictUtf32LittleEndian = new UTF32Encoding(false, false, true);
    private static readonly UTF32Encoding StrictUtf32BigEndian = new UTF32Encoding(true, false, true);

    public static FileStream OpenFileStream(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // Downstream readers provide their own large buffers, so an additional FileStream buffer is redundant.
        return new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.SequentialScan | FileOptions.Asynchronous,
            BufferSize = 0
        });
    }

    /// <summary>Exposes the content of a Unicode text stream as strictly validated UTF-8 bytes.</summary>
    /// <param name="stream">A readable, seekable stream positioned at the start of the text.</param>
    /// <param name="detectedEncoding">Receives the byte-order-mark encoding, or UTF-8 when the stream has no byte-order mark.</param>
    /// <returns>A readable UTF-8 stream that owns <paramref name="stream" />.</returns>
    /// <remarks>
    /// UTF-8, little- and big-endian UTF-16, and little- and big-endian UTF-32 byte-order marks are consumed.
    /// Invalid source text and invalid UTF-8 output throw fallback exceptions while reading.
    /// Disposing the returned stream also disposes <paramref name="stream" />.
    /// </remarks>
    public static Stream TranscodeToUTF8(Stream stream, out TextEncoding detectedEncoding)
    {
        detectedEncoding = DetectPreamble(stream);

        // UTF-8 input only needs validating; transcoding it to UTF-8 again would decode and re-encode every byte.
        if (detectedEncoding == TextEncoding.Utf8)
            return new Utf8ValidatingStream(stream);

        return Encoding.CreateTranscodingStream(stream, GetStrictEncoding(detectedEncoding), StrictUtf8);
    }

    /// <summary>Detects the Unicode byte-order mark at the stream's current position.</summary>
    /// <param name="stream">A readable, seekable stream.</param>
    /// <returns>The encoding identified by the byte-order mark, or UTF-8 when no mark is present.</returns>
    /// <remarks>If a byte-order mark is found, only its bytes are consumed; otherwise, the stream position is unchanged.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="stream" /> is <see langword="null" />.</exception>
    public static TextEncoding DetectPreamble(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        // Read the longest supported preamble, classify its big-endian signature, then consume only the matched bytes.
        long startPosition = stream.Position;
        Span<byte> buffer = stackalloc byte[sizeof(uint)];
        int bytesToRead = (int)Math.Clamp(stream.Length - startPosition, 0, buffer.Length);
        stream.ReadExactly(buffer[..bytesToRead]);

        uint signature = BinaryPrimitives.ReadUInt32BigEndian(buffer);

        (TextEncoding Encoding, int PreambleLength) result = signature switch
        {
            // A two-byte UTF-16 LE preamble has the same zero-padded signature.
            0xfffe0000 when bytesToRead == sizeof(uint) => (TextEncoding.Utf32LittleEndian, 4),
            0x0000feff => (TextEncoding.Utf32BigEndian, 4),
            _ when (signature & 0xffffff00) == 0xefbbbf00 => (TextEncoding.Utf8, 3),
            _ when signature >> 16 == 0xfffe => (TextEncoding.Utf16LittleEndian, 2),
            _ when signature >> 16 == 0xfeff => (TextEncoding.Utf16BigEndian, 2),
            _ => (TextEncoding.Utf8, 0)
        };

        stream.Position = startPosition + result.PreambleLength;
        return result.Encoding;
    }

    private static Encoding GetStrictEncoding(TextEncoding encoding) => encoding switch
    {
        TextEncoding.Utf16LittleEndian => StrictUtf16LittleEndian,
        TextEncoding.Utf16BigEndian => StrictUtf16BigEndian,
        TextEncoding.Utf32LittleEndian => StrictUtf32LittleEndian,
        TextEncoding.Utf32BigEndian => StrictUtf32BigEndian,
        _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, "Unsupported text encoding.")
    };
}