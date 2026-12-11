using System.Globalization;
using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Generator.Python.Internal;

/// <summary>Formats literals. Integers are canonical Python integers; arrays and records are tuples.</summary>
internal sealed class PythonLiterals(GeneratorEncoding encoding, Func<IrLiteral, string?> reference) : LiteralFormatter(reference)
{
    private readonly PythonText _text = new PythonText(encoding);

    // Python source carries no type names.
    public override string Type(IrType type) => "";

    /// <summary>Formats a tuple display, including the trailing comma a single element requires.</summary>
    public static string Tuple(IEnumerable<string> elements)
    {
        string[] items = elements.ToArray();
        return items.Length == 1 ? $"({items[0]},)" : $"({string.Join(", ", items)})";
    }

    protected override string Boolean(bool value) => value ? "True" : "False";
    protected override string Signed(long value, IrTypeKind kind, bool element) => InvariantNumber(value);
    protected override string Unsigned(ulong value, IrTypeKind kind, bool element) => InvariantNumber(value);
    protected override string FormatCharacter(uint value, IrCharacterKind kind) => InvariantNumber(value);
    protected override string FormatString(ReadOnlySpan<char> value) => _text.Literal(value);
    protected override string FormatNull(IrType type) => "None";

    protected override string Format(float value) => float.IsNaN(value) ? $"_fd_f32(0x{BitConverter.SingleToUInt32Bits(value).ToString("X8", CultureInfo.InvariantCulture)})" : Format((double)value);

    protected override string Format(double value)
    {
        if (double.IsNaN(value))
            return $"_fd_f64(0x{BitConverter.DoubleToUInt64Bits(value).ToString("X16", CultureInfo.InvariantCulture)})";

        if (double.IsInfinity(value))
            return value > 0 ? "_fd_inf" : "-_fd_inf";

        if (value == 0 && double.IsNegative(value))
            return "_fd_negative_zero";

        // Round-trip formatting of the widened value keeps float32 values exact.
        string number = value.ToString("R", CultureInfo.InvariantCulture);
        return number.AsSpan().IndexOfAny('.', 'E') >= 0 ? number : number + ".0";
    }

    protected override string Aggregate(IrLiteral literal) => literal switch
    {
        IrArrayLiteralBase array => Tuple(Elements(array)),
        IrRecordLiteral record => Tuple(record.Fields.Select(Element)),
        _ => throw new NotSupportedException($"Unsupported aggregate '{literal.GetType().Name}'.")
    };
}