using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Generators.EarlyExits;

using static IrFactory;

internal static class EarlyExitOptimizer
{
    internal static IrExpression Visit(IrExpression value)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();

        if (value is IrLogicalExpression logical)
        {
            IrExpression left = Visit(logical.Left);
            IrExpression right = Visit(logical.Right);
            bool and = logical.Operation == LogicalOperation.AndAlso;
            if (left is IrBoolLiteral l)
                return l.Value == and ? right : left;

            if (right is IrBoolLiteral r)
                return r.Value == and ? left : right;

            return new IrLogicalExpression(logical.Operation, left, right);
        }

        if (value is IrConversionExpression conversion)
            return Convert(conversion.Type, Visit(conversion.Operand));

        if (value is not IrBinaryExpression binary)
            return value;

        IrExpression a = Visit(binary.Left);
        IrExpression b = Visit(binary.Right);

        if (a.Type.IsIntegral)
        {
            ulong mask = a.Type.BitWidth == 64 ? ulong.MaxValue : (1UL << a.Type.BitWidth) - 1;
            ulong? av = Bits(a);
            ulong? bv = Bits(b);
            bool az = av == 0;
            bool bz = bv == 0;

            if (binary.Operation == BinaryOperation.And)
            {
                if (av == mask)
                    return b;

                if (bv == mask)
                    return a;
            }

            if (binary.Operation == BinaryOperation.Or)
            {
                if (av == mask)
                    return a;

                if (bv == mask)
                    return b;
            }

            ulong min = a.Type.IsSignedIntegral ? 1UL << (a.Type.BitWidth - 1) : 0;
            ulong max = a.Type.IsSignedIntegral ? min - 1 : mask;
            if (bv == min && binary.Operation is BinaryOperation.GreaterThanOrEqual or BinaryOperation.LessThan)
                return Bool(binary.Operation == BinaryOperation.GreaterThanOrEqual);

            if (bv == max && binary.Operation is BinaryOperation.LessThanOrEqual or BinaryOperation.GreaterThan)
                return Bool(binary.Operation == BinaryOperation.LessThanOrEqual);

            if (binary.Operation == BinaryOperation.And && (az || bz))
                return Default(a.Type);

            if (binary.Operation is BinaryOperation.Add or BinaryOperation.Or or BinaryOperation.ExclusiveOr)
            {
                if (az)
                    return b;

                if (bz)
                    return a;
            }

            if (binary.Operation is BinaryOperation.Subtract or BinaryOperation.ShiftLeft or BinaryOperation.ShiftRight && bz)
                return a;

            if (az && bz && binary.Operation is BinaryOperation.Equal or BinaryOperation.NotEqual)
                return Bool(binary.Operation == BinaryOperation.Equal);
        }

        return Binary(binary.Operation, a, b);
    }

    private static ulong? Bits(IrExpression value) => value switch
    {
        IrU64Literal literal => literal.Value,
        IrU32Literal literal => literal.Value,
        IrU16Literal literal => literal.Value,
        IrU8Literal literal => literal.Value,
        IrI64Literal literal => unchecked((ulong)literal.Value),
        IrI32Literal literal => unchecked((uint)literal.Value),
        IrI16Literal literal => unchecked((ushort)literal.Value),
        IrI8Literal literal => unchecked((byte)literal.Value),
        _ => null
    };
}