using System.Numerics;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal static class IrBitmapIndexRotation
{
    internal static IrExpression? TryReduce(IrBinaryExpression expression)
    {
        if (expression is not { Operation: BinaryOperation.Equal or BinaryOperation.NotEqual, Right: IrU64Literal { Value: 0 }, Left: IrBinaryExpression masked } || masked is not
            {
                Operation: BinaryOperation.And,
                Right: IrU64Literal mask,
                Left: IrBinaryExpression
                {
                    Operation: BinaryOperation.ShiftLeft,
                    Left: IrU64Literal { Value: 1 },
                    Right: IrBinaryExpression
                    {
                        Operation: BinaryOperation.And,
                        Right: IrI32Literal { Value: 63 },
                        Left: IrConversionExpression
                        {
                            Conversion: ConversionKind.Numeric,
                            Operand: IrBinaryExpression { Right: IrU32Literal delta } offset
                        } index
                    }
                }
            } || index.Type != IrType.I32 || offset.Operation is not (BinaryOperation.Add or BinaryOperation.Subtract))
            return null;

        // Both 32-bit wrapping directions preserve the low six bits. Move the
        // constant offset into the opposite rotation of the bitmap word only for a zero test.
        int amount = (int)(delta.Value & 63);
        ulong rotated = BitOperations.RotateLeft(mask.Value, offset.Operation == BinaryOperation.Subtract ? amount : -amount);
        IrExpression bits = And(ShiftLeft(U64(1), And(Convert(IrType.I32, offset.Left), I32(63))), U64(rotated));
        return new IrBinaryExpression(expression.Operation, bits, expression.Right);
    }
}