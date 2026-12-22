using System.Numerics;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal static class IrBoundedBitmap
{
    internal static (IrVariableExpression Input, ulong Word)? Match(IrExpression value) => value is IrBinaryExpression
    {
        Operation: BinaryOperation.And,
        Right: IrU64Literal word,
        Left: IrBinaryExpression
        {
            Operation: BinaryOperation.ShiftLeft,
            Left: IrU64Literal { Value: 1 },
            Right: IrBinaryExpression
            {
                Operation: BinaryOperation.And,
                Left: IrVariableExpression input,
                Right: IrI32Literal { Value: 63 }
            }
        }
    }
        ? (input, word.Value)
        : null;

    internal static IrExpression? TryReduce(IrBinaryExpression bounds, IrBinaryExpression bitmap, bool and, IrOptimizerOptions options)
    {
        if (bounds.Operation is not (BinaryOperation.LessThanOrEqual or BinaryOperation.GreaterThan) || bounds.Right is not IrU32Literal { Value: < 64 } width || bitmap.Operation != (and ? BinaryOperation.NotEqual : BinaryOperation.Equal) || bitmap.Right is not IrU64Literal { Value: 0 } || Match(bitmap.Left) is not {} test)
            return null;

        uint start = 0;
        IrExpression index = bounds.Left;

        if (index is IrBinaryExpression { Operation: BinaryOperation.Subtract, Right: IrU32Literal offset } subtraction)
        {
            start = offset.Value;
            index = subtraction.Left;
        }

        if (index is not IrConversionExpression { Conversion: ConversionKind.Numeric, Operand: IrVariableExpression input } || input.VariableId != test.Input.VariableId)
            return null;

        ulong allowed = BitOperations.RotateRight(test.Word, (int)(start & 63)) & (ulong.MaxValue >> (63 - (int)width.Value));

        // An excluded interval is redundant when the bitmap already rejects every residue it contains.
        if (bounds.Operation == (and ? BinaryOperation.GreaterThan : BinaryOperation.LessThanOrEqual))
            return options.BoundedBitmapMasks && allowed == 0 ? bitmap : null;

        if (allowed == 0)
            return Bool(!and);

        int count = BitOperations.PopCount(allowed);

        // Larger sets and bucket lookups have more variable code generation across backends.
        if (count != 1 && (!options.BoundedBitmapMasks || count is not (2 or 4)))
            return null;

        uint first = unchecked(start + (uint)BitOperations.TrailingZeroCount(allowed));
        uint differing = 0;
        for (ulong remaining = allowed & (allowed - 1); remaining != 0; remaining &= remaining - 1)
            differing |= first ^ unchecked(start + (uint)BitOperations.TrailingZeroCount(remaining));

        // Every accepted value agrees outside the varying bits. The count proves that every combination of those bits is accepted.
        if (BitOperations.PopCount(differing) != BitOperations.Log2((uint)count))
            return null;

        IrExpression value = differing == 0 ? input : And(input, I32(unchecked((int)~differing)));
        return Binary(and ? BinaryOperation.Equal : BinaryOperation.NotEqual, value, I32(unchecked((int)(first & ~differing))));
    }
}