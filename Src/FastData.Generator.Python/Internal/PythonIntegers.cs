using System.Globalization;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Generator.Python.Internal;

/// <summary>Keeps Python's unbounded integers equal to the IR's fixed-width values.</summary>
/// <remarks>
/// Every rendered integer is the canonical value of its IR type. The IR guarantees representable signed arithmetic, unsigned division and
/// modulo, and shift counts below the width, so only unsigned results that can exceed their width and narrowing conversions need masking.
/// </remarks>
internal static class PythonIntegers
{
    /// <summary>Whether an operation's mathematical result can exceed its unsigned type and must wrap.</summary>
    public static bool Wraps(IrBinaryExpression binary) => binary.Type.IsUnsignedIntegral && binary.Operation is BinaryOperation.Add or BinaryOperation.Subtract or BinaryOperation.Multiply or BinaryOperation.ShiftLeft;

    /// <summary>Whether every value of the source type is also a value of the target type, so a numeric conversion is the identity.</summary>
    public static bool Preserves(IrType source, IrType target) => source.IsSignedIntegral
        ? target.IsSignedIntegral && target.BitWidth >= source.BitWidth
        : target.BitWidth > source.BitWidth || (target.BitWidth == source.BitWidth && target.IsUnsignedIntegral);

    /// <summary>Keeps the low bits of any integer at the target width, interpreted with the target's signedness.</summary>
    public static string Truncate(string value, IrType target)
    {
        string masked = $"({value} & {Hex(target.BitWidth == 64 ? ulong.MaxValue : (1UL << target.BitWidth) - 1)})";
        if (!target.IsSignedIntegral)
            return masked;

        string sign = Hex(1UL << (target.BitWidth - 1));
        return $"(({masked} ^ {sign}) - {sign})";
    }

    private static string Hex(ulong value) => "0x" + value.ToString("X", CultureInfo.InvariantCulture);
}