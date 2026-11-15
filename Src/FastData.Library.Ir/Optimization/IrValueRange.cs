using System.Numerics;
using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

/// <summary>A sound, inclusive interval for the value of an integral expression.</summary>
/// <remarks>
/// The interval describes the value whenever the expression completes without trapping, so it says nothing about whether it traps. Anything the analysis cannot prove widens to the full range of the type. Values are tracked as mathematical integers, so signed and unsigned types share one
/// representation.
/// </remarks>
internal readonly record struct IrValueRange(BigInteger Min, BigInteger Max)
{
    internal bool ExcludesZero => Min > 0 || Max < 0;

    internal bool IsConstant => Min == Max;

    internal bool Fits(IrType type)
    {
        IrValueRange full = Full(type);
        return Min >= full.Min && Max <= full.Max;
    }

    internal static IrValueRange Full(IrType type)
    {
        int width = type.BitWidth;
        return type.IsSignedIntegral ? new IrValueRange(-(BigInteger.One << (width - 1)), (BigInteger.One << (width - 1)) - 1) : new IrValueRange(BigInteger.Zero, (BigInteger.One << width) - 1);
    }

    /// <summary>Computes the range of an integral expression from the ranges of its operands.</summary>
    internal static IrValueRange Compute(IrExpression expression, IrOptimizationContext context)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        IrType type = expression.Type;
        IrValueRange full = Full(type);

        switch (expression)
        {
            case IrLiteral literal:
            {
                ulong? bits = IrExpressionReducer.Bits(literal);
                if (bits == null)
                    return full;

                int shift = 64 - type.BitWidth;
                BigInteger value = type.IsSignedIntegral ? new BigInteger(unchecked((long)(bits.Value << shift)) >> shift) : new BigInteger(bits.Value);
                return new IrValueRange(value, value);
            }
            case IrConversionExpression { Conversion: ConversionKind.Numeric } conversion when conversion.Operand.Type.IsIntegral:
            {
                // Widening keeps the range. Narrowing keeps it only when every value is representable, otherwise the low bits wrap.
                IrValueRange operand = context.Range(conversion.Operand);
                return operand.Fits(type) ? operand : full;
            }
            case IrBinaryExpression binary when binary.Left.Type.IsIntegral && binary.Right.Type.IsIntegral:
                return Binary(binary, type, context.Range(binary.Left), context.Range(binary.Right), full);
            default:
                return full;
        }
    }

    /// <summary>The mathematical result interval of an add, subtract or multiply, before any wrapping or overflow.</summary>
    internal static IrValueRange Arithmetic(BinaryOperation operation, IrValueRange a, IrValueRange b)
    {
        switch (operation)
        {
            case BinaryOperation.Add:
                return new IrValueRange(a.Min + b.Min, a.Max + b.Max);
            case BinaryOperation.Subtract:
                return new IrValueRange(a.Min - b.Max, a.Max - b.Min);
            default:
            {
                BigInteger p1 = a.Min * b.Min;
                BigInteger p2 = a.Min * b.Max;
                BigInteger p3 = a.Max * b.Min;
                BigInteger p4 = a.Max * b.Max;
                return new IrValueRange(BigInteger.Min(BigInteger.Min(p1, p2), BigInteger.Min(p3, p4)), BigInteger.Max(BigInteger.Max(p1, p2), BigInteger.Max(p3, p4)));
            }
        }
    }

    private static IrValueRange Binary(IrBinaryExpression binary, IrType type, IrValueRange a, IrValueRange b, IrValueRange full)
    {
        if (!type.IsIntegral)
            return full;

        switch (binary.Operation)
        {
            case BinaryOperation.Add or BinaryOperation.Subtract or BinaryOperation.Multiply:
                // A result outside the type either traps (signed) or wraps (unsigned), so only an exact fit is kept.
                return Restrict(Arithmetic(binary.Operation, a, b), type, full);
            case BinaryOperation.Divide:
            {
                if (!b.ExcludesZero)
                    return type.IsUnsignedIntegral ? new IrValueRange(BigInteger.Zero, a.Max) : full;

                // The divisor has one sign, so truncating division is monotone in each operand and the extremes lie at the corners.
                BigInteger q1 = a.Min / b.Min;
                BigInteger q2 = a.Min / b.Max;
                BigInteger q3 = a.Max / b.Min;
                BigInteger q4 = a.Max / b.Max;
                return Restrict(new IrValueRange(BigInteger.Min(BigInteger.Min(q1, q2), BigInteger.Min(q3, q4)), BigInteger.Max(BigInteger.Max(q1, q2), BigInteger.Max(q3, q4))), type, full);
            }
            case BinaryOperation.Modulo:
            {
                // The remainder has the dividend's sign and a magnitude below the largest possible divisor. A zero divisor traps, so it does not matter here.
                BigInteger limit = BigInteger.Max(BigInteger.Abs(b.Min), BigInteger.Abs(b.Max));
                if (limit.IsZero)
                    return full;

                BigInteger bound = limit - 1;
                BigInteger lo = a.Min >= 0 ? BigInteger.Zero : BigInteger.Max(a.Min, -bound);
                BigInteger hi = a.Max <= 0 ? BigInteger.Zero : BigInteger.Min(a.Max, bound);
                return Restrict(new IrValueRange(lo, hi), type, full);
            }
            case BinaryOperation.And:
            {
                // With a non-negative operand, clearing bits can only shrink the result below that operand.
                bool aNonNegative = a.Min >= 0;
                bool bNonNegative = b.Min >= 0;
                if (aNonNegative && bNonNegative)
                    return new IrValueRange(BigInteger.Zero, BigInteger.Min(a.Max, b.Max));

                if (aNonNegative)
                    return new IrValueRange(BigInteger.Zero, a.Max);

                return bNonNegative ? new IrValueRange(BigInteger.Zero, b.Max) : full;
            }
            case BinaryOperation.Or or BinaryOperation.ExclusiveOr:
            {
                if (a.Min < 0 || b.Min < 0)
                    return full;

                BigInteger top = BigInteger.Max(a.Max, b.Max);
                BigInteger hi = (BigInteger.One << (int)top.GetBitLength()) - 1;
                BigInteger lo = binary.Operation == BinaryOperation.Or ? BigInteger.Max(a.Min, b.Min) : BigInteger.Zero;
                return Restrict(new IrValueRange(lo, hi), type, full);
            }
            case BinaryOperation.ShiftLeft or BinaryOperation.ShiftRight:
            {
                // Counts outside [0, width) trap, so the range only has to describe completed shifts.
                if (b.Min < 0 || b.Max >= type.BitWidth || a.Min < 0)
                    return full;

                if (binary.Operation == BinaryOperation.ShiftRight)
                    return new IrValueRange(a.Min >> (int)b.Max, a.Max >> (int)b.Min);

                return Restrict(new IrValueRange(a.Min << (int)b.Min, a.Max << (int)b.Max), type, full);
            }
            default:
                return full;
        }
    }

    private static IrValueRange Restrict(IrValueRange range, IrType type, IrValueRange full) => range.Fits(type) ? range : full;
}