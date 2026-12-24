using System.Globalization;
using System.Text;
using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Operations;

namespace Genbox.FastData.Generator.Python.Internal;

/// <summary>Formats text literals and builtin operations. ASCII and UTF-8 text is <c>bytes</c>; UTF-16 text is a tuple of code units, so ordering follows code units.</summary>
internal sealed class PythonText(GeneratorEncoding encoding)
{
    private bool Utf16 => encoding == GeneratorEncoding.Utf16CodeUnits;

    // Byte reads need bytes, and case-insensitive comparison of unit tuples falls back to IR.
    public static IrBuiltinOperation SupportedBuiltins(GeneratorEncoding encoding) => encoding == GeneratorEncoding.Utf16CodeUnits
        ? IrBuiltins.All & ~(IrBuiltins.ByteReads | IrBuiltinOperation.TextEqualsAtAsciiIgnoreCase)
        : IrBuiltins.All;

    /// <summary>Converts a public key to the stored form. Text that the encoding cannot represent returns the miss.</summary>
    public static string Normalize(GeneratorEncoding encoding, string miss)
    {
        if (encoding == GeneratorEncoding.Utf16CodeUnits)
        {
            return """
                   if _fd_isinstance(key, _fd_str):
                       key = _fd_units(key)
                   """;
        }

        string codec = encoding == GeneratorEncoding.AsciiBytes ? "ascii" : "utf-8";
        return $"""
                if _fd_type(key) is not _fd_bytes:
                    if _fd_isinstance(key, _fd_str):
                        try:
                            key = key.encode('{codec}')
                        except _fd_UnicodeEncodeError:
                            return {miss}
                    elif _fd_isinstance(key, (_fd_bytearray, _fd_memoryview)):
                        key = _fd_bytes(key)
                """;
    }

    public string Literal(ReadOnlySpan<char> value)
    {
        if (Utf16)
        {
            string[] units = new string[value.Length];
            for (int i = 0; i < value.Length; i++)
                units[i] = InvariantNumber((ushort)value[i]);

            return PythonLiterals.Tuple(units);
        }

        StringBuilder text = new StringBuilder("b'");

        foreach (byte unit in EncodeBytes(value, encoding))
        {
            if (unit is (byte)'\\' or (byte)'\'')
                text.Append('\\').Append((char)unit);
            else if (unit is >= 0x20 and <= 0x7E)
                text.Append((char)unit);
            else
                text.Append("\\x").Append(unit.ToString("x2", CultureInfo.InvariantCulture));
        }

        return text.Append('\'').ToString();
    }

    public string Call(IrBuiltinOperation operation, string[] arguments)
    {
        string text = arguments[0];
        return operation switch
        {
            IrBuiltinOperation.TextLength => $"_fd_len({text})",
            IrBuiltinOperation.TextUnitAt or IrBuiltinOperation.ReadU8 => $"{text}[{arguments[1]}]",
            IrBuiltinOperation.TextIsAscii => Utf16 ? $"_fd_all(unit < 128 for unit in {text})" : $"{text}.isascii()",
            IrBuiltinOperation.TextEqualsAt => Utf16 ? $"_fd_equals_at({text}, {arguments[1]}, {arguments[2]})" : $"{text}.startswith({arguments[2]}, {arguments[1]})",
            IrBuiltinOperation.TextEqualsAtAsciiIgnoreCase => $"_fd_equals_at_ignore_case({text}, {arguments[1]}, {arguments[2]})",
            IrBuiltinOperation.ReadU16LittleEndian => $"_fd_read16({text}, {arguments[1]})[0]",
            IrBuiltinOperation.ReadU32LittleEndian => $"_fd_read32({text}, {arguments[1]})[0]",
            IrBuiltinOperation.ReadU64LittleEndian => $"_fd_read64({text}, {arguments[1]})[0]",
            IrBuiltinOperation.MultiplyHigh => $"(({text} * {arguments[1]}) >> 64)",
            IrBuiltinOperation.PopCount => $"({text}).bit_count()",
            IrBuiltinOperation.TrailingZeroCount => $"_fd_tzcnt({text})",
            _ => throw new NotSupportedException($"Unsupported Python builtin '{operation}'.")
        };
    }
}