using System.Globalization;
using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Generator.CSharp;

/// <summary>Formats C# text types, literals, comparisons, and runtime operations.</summary>
public sealed class CSharpText
{
    private static readonly IrBuiltinOperation[] _readOperations =
    [
        IrBuiltinOperation.ReadU8,
        IrBuiltinOperation.ReadU16LittleEndian,
        IrBuiltinOperation.ReadU32LittleEndian,
        IrBuiltinOperation.ReadU64LittleEndian
    ];
    private readonly string _callPrefix;
    private readonly GeneratorEncoding _encoding;
    private readonly Func<string, string> _helperName;

    /// <summary>Creates text formatting for the selected encoding.</summary>
    public CSharpText(GeneratorEncoding encoding) : this(encoding, static name => name, "") {}

    internal CSharpText(GeneratorEncoding encoding, Func<string, string> helperName, string callPrefix)
    {
        _encoding = encoding;
        _helperName = helperName;
        _callPrefix = callPrefix;
        IsUtf16 = encoding == GeneratorEncoding.Utf16CodeUnits;
        Type = IsUtf16 ? "string" : "byte[]";
    }

    /// <summary>Whether text uses UTF-16 code units.</summary>
    public bool IsUtf16 { get; }

    /// <summary>The C# text type.</summary>
    public string Type { get; }

    internal static string SpanType => "ReadOnlySpan<byte>";

    private string HelperCall(string name) => _callPrefix + _helperName(name);

    /// <summary>Formats content equality, including null values.</summary>
    public string Equal(string left, string right)
    {
        if (IsUtf16)
            return $"{left} == {right}";

        return $"{HelperCall("EqualsText")}({left}, {right})";
    }

    /// <summary>Formats content equality or ordering in the selected encoding.</summary>
    public string StringComparison(BinaryOperation operation, string left, string right) => operation switch
    {
        BinaryOperation.Equal => Equal(left, right),
        BinaryOperation.NotEqual => IsUtf16 ? $"{left} != {right}" : "!" + Equal(left, right),
        _ => $"{(IsUtf16 ? "string.CompareOrdinal" : HelperCall("CompareText"))}({left}, {right}) {CStyleOperators.Symbol(operation)} 0"
    };

    /// <summary>Formats a string literal in the selected encoding.</summary>
    internal string Literal(ReadOnlySpan<char> value)
    {
        if (IsUtf16)
            return Quote(value, '"', static (text, unit) => text.Append(@"\u").Append(unit.ToString("X4", CultureInfo.InvariantCulture)));

        return $"new byte[] {{ {string.Join(", ", EncodeBytes(value, _encoding).Select(InvariantNumber))} }}";
    }

    /// <summary>Formats byte text as constant data, which needs no array.</summary>
    internal string SpanLiteral(ReadOnlySpan<char> value)
    {
        _ = EncodeBytes(value, _encoding); // Rejects non-ASCII text in ASCII mode, which u8 would encode as UTF-8.
        return Quote(value, '"', static (text, unit) => text.Append(@"\u").Append(unit.ToString("X4", CultureInfo.InvariantCulture))) + "u8";
    }

    internal int ByteCount(ReadOnlySpan<char> value) => EncodeBytes(value, _encoding).Length;

    // The first operand can be null, which an empty span does not equal.
    internal string SpanEqual(string text, string span) => $"{HelperCall("EqualsText")}({text}, {span})";
    internal string SpanCompare(string text, string span) => $"{HelperCall("CompareText")}({text}, {span})";

    /// <summary>Formats a UTF-16 character literal.</summary>
    internal static string Character(uint value) => Quote(((char)value).ToString(), '\'', static (text, unit) => text.Append(@"\u").Append(unit.ToString("X4", CultureInfo.InvariantCulture)));

    /// <summary>Formats a builtin call. Byte text arguments convert to spans.</summary>
    internal string Call(IrBuiltinOperation operation, string[] arguments) => operation switch
    {
        IrBuiltinOperation.ReadU8 or IrBuiltinOperation.ReadU16LittleEndian or IrBuiltinOperation.ReadU32LittleEndian or IrBuiltinOperation.ReadU64LittleEndian when !IsUtf16 => $"{HelperCall(ReadHelper(operation).Name)}({arguments[0]}, {arguments[1]})",
        IrBuiltinOperation.TextUnitAt when !IsUtf16 => $"{arguments[0]}[{arguments[1]}]",
        IrBuiltinOperation.TextLength when !IsUtf16 => $"{arguments[0]}.Length",
        IrBuiltinOperation.TextEqualsAt when !IsUtf16 => $"{arguments[0]}.Slice({arguments[1]}).StartsWith({arguments[2]})",
        IrBuiltinOperation.TextEqualsAtAsciiIgnoreCase when !IsUtf16 => $"{HelperCall("EqualsAtAsciiIgnoreCase")}({arguments[0]}, {arguments[1]}, {arguments[2]})",
        IrBuiltinOperation.ReadU8 or IrBuiltinOperation.ReadU16LittleEndian or IrBuiltinOperation.ReadU32LittleEndian or IrBuiltinOperation.ReadU64LittleEndian => $"{HelperCall(ReadHelper(operation).Name)}({arguments[0]}!, {arguments[1]})",
        IrBuiltinOperation.TextUnitAt => $"{arguments[0]}![{arguments[1]}]",
        IrBuiltinOperation.TextLength => $"{arguments[0]}!.Length",
        IrBuiltinOperation.TextEqualsAt => $"({arguments[0]}).AsSpan({arguments[1]}).StartsWith(({arguments[2]}).AsSpan())",
        IrBuiltinOperation.TextEqualsAtAsciiIgnoreCase => $"{HelperCall("EqualsAtAsciiIgnoreCase")}({arguments[0]}!, {arguments[1]}, {arguments[2]}!)",
        IrBuiltinOperation.TextIsAscii => $"System.Text.Ascii.IsValid({arguments[0]})",
        _ => throw new NotSupportedException($"Builtin '{operation}' has no C# implementation.")
    };

    internal IEnumerable<string> Helpers(IrBuiltinOperation required, bool nullableKeys)
    {
        if (!IsUtf16)
        {
            yield return $"internal static bool {_helperName("EqualsText")}(byte[]? left, ReadOnlySpan<byte> right) => left is not null && left.AsSpan().SequenceEqual(right);";
            yield return $"internal static int {_helperName("CompareText")}(byte[]? left, ReadOnlySpan<byte> right) => left is null ? -1 : left.AsSpan().SequenceCompareTo(right);";
        }

        if (!IsUtf16 && nullableKeys)
        {
            yield return $"internal static bool {_helperName("EqualsText")}(byte[]? left, byte[]? right) => ReferenceEquals(left, right) || (left is not null && right is not null && left.AsSpan().SequenceEqual(right.AsSpan()));";
            yield return $"internal static int {_helperName("CompareText")}(byte[]? left, byte[]? right) => ReferenceEquals(left, right) ? 0 : left is null ? -1 : right is null ? 1 : left.AsSpan().SequenceCompareTo(right.AsSpan());";
        }

        if (required.HasFlag(IrBuiltinOperation.TextEqualsAtAsciiIgnoreCase))
        {
            yield return $"""
                          [MethodImpl(MethodImplOptions.AggressiveInlining)]
                          internal static bool {_helperName("EqualsAtAsciiIgnoreCase")}{(IsUtf16 ? "(string text, int offset, string fragment) => System.Text.Ascii.EqualsIgnoreCase(text.AsSpan(offset, fragment.Length), fragment.AsSpan())" : "(ReadOnlySpan<byte> text, int offset, ReadOnlySpan<byte> fragment) => System.Text.Ascii.EqualsIgnoreCase(text.Slice(offset, fragment.Length), fragment)")};
                          """;
        }

        foreach (IrBuiltinOperation operation in _readOperations)
        {
            if (required.HasFlag(operation))
                yield return ReadHelperSource(ReadHelper(operation));
        }
    }

    // UTF-16 byte offsets refer to little-endian code units; byte arrays already use byte offsets.
    // Generated code targets little-endian hosts.
    private string ReadHelperSource((string Name, string ReadType, string ResultType) helper)
    {
        string firstByte = IsUtf16
            ? "Unsafe.As<char, byte>(ref MemoryMarshal.GetReference(text.AsSpan()))"
            : "MemoryMarshal.GetReference(text)";

        return $"""
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                internal static {helper.ResultType} {_helperName(helper.Name)}({(IsUtf16 ? "string" : SpanType)} text, int offset) => Unsafe.ReadUnaligned<{helper.ReadType}>(ref Unsafe.Add(ref {firstByte}, offset));
                """;
    }

    private static (string Name, string ReadType, string ResultType) ReadHelper(IrBuiltinOperation operation) => operation switch
    {
        IrBuiltinOperation.ReadU8 => ("ReadU8", "byte", "uint"),
        IrBuiltinOperation.ReadU16LittleEndian => ("ReadU16", "ushort", "uint"),
        IrBuiltinOperation.ReadU32LittleEndian => ("ReadU32", "uint", "uint"),
        IrBuiltinOperation.ReadU64LittleEndian => ("ReadU64", "ulong", "ulong"),
        _ => throw new NotSupportedException($"Unsupported byte-read builtin '{operation}'.")
    };
}