using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Genbox.FastData.Library.Import;

/// <summary>Parses line-oriented text data into typed values.</summary>
public static class ValueParser
{
    private const NumberStyles IntegerStyles = NumberStyles.AllowLeadingSign;
    private const NumberStyles FloatingPointStyles = IntegerStyles | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;

    public static T Parse<T>(ReadOnlySequence<byte> line, long lineNumber)
    {
        if (line.IsSingleSegment)
            return Parse<T>(line.FirstSpan, lineNumber);

        // Coalesce a segmented line into pooled contiguous storage, then use the same strict parser path.
        int length = checked((int)line.Length);
        byte[] rented = ArrayPool<byte>.Shared.Rent(length);

        try
        {
            Span<byte> buffer = rented.AsSpan(0, length);
            line.CopyTo(buffer);
            return Parse<T>(buffer, lineNumber);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    private static T Parse<T>(ReadOnlySpan<byte> line, long lineNumber)
    {
        // The (T)(object) casts are removed by the JIT for value types, so no boxing occurs.
        if (typeof(T) == typeof(sbyte))
            return (T)(object)ParseSByte(line, lineNumber);

        if (typeof(T) == typeof(byte))
            return (T)(object)ParseByte(line, lineNumber);

        if (typeof(T) == typeof(short))
            return (T)(object)ParseInt16(line, lineNumber);

        if (typeof(T) == typeof(ushort))
            return (T)(object)ParseUInt16(line, lineNumber);

        if (typeof(T) == typeof(int))
            return (T)(object)ParseInt32(line, lineNumber);

        if (typeof(T) == typeof(uint))
            return (T)(object)ParseUInt32(line, lineNumber);

        if (typeof(T) == typeof(long))
            return (T)(object)ParseInt64(line, lineNumber);

        if (typeof(T) == typeof(ulong))
            return (T)(object)ParseUInt64(line, lineNumber);

        if (typeof(T) == typeof(float))
            return (T)(object)ParseSingle(line, lineNumber);

        if (typeof(T) == typeof(double))
            return (T)(object)ParseDouble(line, lineNumber);

        if (typeof(T) == typeof(char))
            return (T)(object)ParseChar(line, lineNumber);

        if (typeof(T) == typeof(string))
            return (T)(object)ParseString(line, lineNumber);

        throw new NotSupportedException($"{typeof(T).Name} is not a supported value type.");
    }

    private static sbyte ParseSByte(ReadOnlySpan<byte> l, long ln) => Utf8Parser.TryParse(l, out sbyte v, out int c) && c == l.Length ? v : ParseNumber<sbyte>(l, ln, IntegerStyles);
    private static byte ParseByte(ReadOnlySpan<byte> l, long ln) => Utf8Parser.TryParse(l, out byte v, out int c) && c == l.Length ? v : ParseNumber<byte>(l, ln, IntegerStyles);
    private static short ParseInt16(ReadOnlySpan<byte> l, long ln) => Utf8Parser.TryParse(l, out short v, out int c) && c == l.Length ? v : ParseNumber<short>(l, ln, IntegerStyles);
    private static ushort ParseUInt16(ReadOnlySpan<byte> l, long ln) => Utf8Parser.TryParse(l, out ushort v, out int c) && c == l.Length ? v : ParseNumber<ushort>(l, ln, IntegerStyles);
    private static int ParseInt32(ReadOnlySpan<byte> l, long ln) => Utf8Parser.TryParse(l, out int v, out int c) && c == l.Length ? v : ParseNumber<int>(l, ln, IntegerStyles);
    private static uint ParseUInt32(ReadOnlySpan<byte> l, long ln) => Utf8Parser.TryParse(l, out uint v, out int c) && c == l.Length ? v : ParseNumber<uint>(l, ln, IntegerStyles);
    private static long ParseInt64(ReadOnlySpan<byte> l, long ln) => Utf8Parser.TryParse(l, out long v, out int c) && c == l.Length ? v : ParseNumber<long>(l, ln, IntegerStyles);
    private static ulong ParseUInt64(ReadOnlySpan<byte> l, long ln) => Utf8Parser.TryParse(l, out ulong v, out int c) && c == l.Length ? v : ParseNumber<ulong>(l, ln, IntegerStyles);
    private static float ParseSingle(ReadOnlySpan<byte> l, long ln) => Utf8Parser.TryParse(l, out float v, out int c) && c == l.Length && float.IsFinite(v) ? v : ParseNumber<float>(l, ln, FloatingPointStyles);
    private static double ParseDouble(ReadOnlySpan<byte> l, long ln) => Utf8Parser.TryParse(l, out double v, out int c) && c == l.Length && double.IsFinite(v) ? v : ParseNumber<double>(l, ln, FloatingPointStyles);

    private static char ParseChar(ReadOnlySpan<byte> line, long lineNumber)
    {
        if (Rune.DecodeFromUtf8(line, out Rune value, out int consumed) == OperationStatus.Done && consumed == line.Length && value.IsBmp)
            return (char)value.Value;

        throw new FormatException($"Line {lineNumber} must contain exactly one UTF-16 character.");
    }

    private static string ParseString(ReadOnlySpan<byte> l, long ln)
    {
        try
        {
            return FileHandler.StrictUtf8.GetString(l);
        }
        catch (DecoderFallbackException ex)
        {
            throw new FormatException($"Line {ln} is not valid UTF-8.", ex);
        }
    }

    private static TNumber ParseNumber<TNumber>(ReadOnlySpan<byte> line, long lineNumber, NumberStyles styles) where TNumber : INumberBase<TNumber>
    {
        if (TNumber.TryParse(line, styles, CultureInfo.InvariantCulture, out TNumber? value) && TNumber.IsFinite(value))
            return value;

        throw new FormatException($"Line {lineNumber} is not a valid finite {typeof(TNumber).Name} value.");
    }
}