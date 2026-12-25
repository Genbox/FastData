using System.Globalization;
using System.Text;
using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Generator.CPlusPlus;

/// <summary>Formats C++ text views, literals, comparisons, and runtime operations.</summary>
public sealed class CPlusPlusText(GeneratorEncoding encoding)
{
    /// <summary>The public text view type; stored text wraps this in std::optional.</summary>
    public string Type { get; } = encoding switch
    {
        GeneratorEncoding.AsciiBytes => "std::span<const std::uint8_t>",
        GeneratorEncoding.Utf8Bytes => "std::u8string_view",
        GeneratorEncoding.Utf16CodeUnits => "std::u16string_view",
        _ => throw new NotSupportedException($"Unsupported C++ text encoding '{encoding}'.")
    };

    /// <summary>The view type of keys inside generated functions; UTF-8 keys use char because callers may pass char text.</summary>
    internal string KeyType => encoding == GeneratorEncoding.Utf8Bytes ? "std::string_view" : Type;

    /// <summary>Declares the conversions behind <see cref="KeyView" />, or null when keys and stored text share a type.</summary>
    internal string? KeyHelpers => encoding != GeneratorEncoding.Utf8Bytes
        ? null
        : """
          // char may read char8_t text, but char8_t may not read char text.
          static std::string_view fdChars(std::u8string_view text) { return { reinterpret_cast<const char*>(text.data()), text.size() }; }
          static std::optional<std::string_view> fdChars(const std::optional<std::u8string_view>& text)
          {
              if (!text)
                  return std::nullopt;
              return fdChars(*text);
          }
          """;

    /// <summary>Formats comparison of optional text views by content, ordering null before non-null.</summary>
    public string Comparison(BinaryOperation operation, string left, string right)
    {
        string symbol = CStyleOperators.Symbol(operation);
        if (encoding != GeneratorEncoding.AsciiBytes)
            return $"({left} {symbol} {right})";

        // std::span has no content comparison operators. Keep the comparator self-contained for companion scopes.
        return $$"""
                 ([](std::optional<{{Type}}> left, std::optional<{{Type}}> right) {
                     if (!left || !right)
                         return static_cast<bool>(left) <=> static_cast<bool>(right);

                     return std::lexicographical_compare_three_way(left->begin(), left->end(), right->begin(), right->end());
                 }({{left}}, {{right}}) {{symbol}} 0)
                 """;
    }

    /// <summary>Converts stored text, optional or not, for use with a key.</summary>
    internal string KeyView(string stored) => encoding == GeneratorEncoding.Utf8Bytes ? $"fdChars({stored})" : stored;

    /// <summary>Formats a literal for use with a key.</summary>
    internal string KeyLiteral(ReadOnlySpan<char> value) => encoding == GeneratorEncoding.Utf8Bytes ? $"{KeyType}{{{Quote(EncodeBytes(value, encoding))}}}" : View(value);

    /// <summary>Formats a stored string literal.</summary>
    internal string Literal(ReadOnlySpan<char> value) => $"std::optional<{Type}>{{{View(value)}}}";

    /// <summary>Formats a plain view literal with storage that outlives it.</summary>
    internal string View(ReadOnlySpan<char> value)
    {
        if (encoding == GeneratorEncoding.Utf16CodeUnits)
        {
            StringBuilder units = new StringBuilder(value.Length * 6);
            foreach (char unit in value)
                units.Append("\\x").Append(((ushort)unit).ToString("X4", CultureInfo.InvariantCulture));

            return $"{Type}{{u\"{units}\", {value.Length}}}";
        }

        byte[] bytes = EncodeBytes(value, encoding);

        if (encoding == GeneratorEncoding.AsciiBytes)
        {
            string elements = string.Join(", ", bytes.Select(InvariantNumber));
            return $$"""
                     []() {
                         static constexpr std::array<std::uint8_t, {{bytes.Length}}> bytes = { {{elements}} };
                         return {{Type}}{bytes};
                     }()
                     """;
        }

        return $"{Type}{{u8{Quote(bytes)}}}";
    }

    private static string Quote(byte[] bytes)
    {
        StringBuilder text = new StringBuilder((bytes.Length * 4) + 16).Append('"');
        foreach (byte item in bytes)
            text.Append("\\x").Append(item.ToString("X2", CultureInfo.InvariantCulture));

        return text.Append("\", ").Append(InvariantNumber(bytes.Length)).ToString();
    }

    /// <summary>Formats native text length and code-unit access.</summary>
    internal string Call(IrBuiltinOperation operation, string[] arguments, bool optional) => operation switch
    {
        IrBuiltinOperation.TextLength => $"static_cast<std::int32_t>(({arguments[0]}){(optional ? "->" : ".")}size())",
        IrBuiltinOperation.TextUnitAt => $"static_cast<{(encoding == GeneratorEncoding.Utf16CodeUnits ? "std::uint16_t" : "std::uint8_t")}>(({(optional ? $"*({arguments[0]})" : arguments[0])})[{arguments[1]}])",
        _ => throw new NotSupportedException($"Unsupported C++ builtin '{operation}'.")
    };
}