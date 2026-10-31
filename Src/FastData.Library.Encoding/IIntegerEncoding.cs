namespace Genbox.FastData.Library.Encoding;

/// <summary>Encodes and decodes unsigned 64-bit integers in a variable-length format.</summary>
public interface IIntegerEncoding
{
    /// <summary>Gets the maximum number of bytes needed for one encoded value.</summary>
    int MaxEncodedLength { get; }

    /// <summary>Gets the encoded byte length of a value.</summary>
    int GetEncodedLength(ulong value);

    /// <summary>Writes a value into a sufficiently sized destination and returns the byte count.</summary>
    int Encode(ulong value, Span<byte> destination);

    /// <summary>Attempts to decode a value and reports how many source bytes were consumed.</summary>
    bool TryDecode(ReadOnlySpan<byte> source, out ulong value, out int bytesRead);
}