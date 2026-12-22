using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal static class IrBitSelectReduction
{
    internal static IrBinaryExpression? TryReduce(IrBinaryExpression binary, IrOptimizationContext context) => binary.Operation == BinaryOperation.Or && binary.Type == IrType.U64 ? TrySelect(binary.Left, binary.Right, context) ?? TrySelect(binary.Right, binary.Left, context) : null;

    private static IrBinaryExpression? TrySelect(IrExpression clear, IrExpression set, IrOptimizationContext context)
    {
        if (clear is not IrBinaryExpression { Operation: BinaryOperation.And } low || set is not IrBinaryExpression { Operation: BinaryOperation.And } high)
            return null;

        IrExpression? mask = ComplementOperand(low.Right);
        IrExpression lowWord = low.Left;

        if (mask == null)
        {
            mask = ComplementOperand(low.Left);
            lowWord = low.Right;
        }

        if (mask == null)
            return null;

        IrExpression highWord;
        if (ReferenceEquals(mask, high.Right))
            highWord = high.Left;
        else if (ReferenceEquals(mask, high.Left))
            highWord = high.Right;
        else
            return null;

        if (UnpackWord(lowWord) is not {} first || UnpackWord(highWord) is not {} second || !ReferenceEquals(first.Bit, second.Bit) || !context.Discardable(mask) || !context.Discardable(first.Bit))
            return null;

        // The identity holds bit by bit for arbitrary masks, including selectors derived from non-ASCII units.
        IrExpression selected = Xor(U64(first.Word), And(U64(first.Word ^ second.Word), mask));
        return And(selected, first.Bit);
    }

    private static IrExpression? ComplementOperand(IrExpression value) => value is IrBinaryExpression { Operation: BinaryOperation.ExclusiveOr, Left: var operand, Right: IrU64Literal { Value: ulong.MaxValue } } ? operand : null;

    private static (IrBinaryExpression Bit, ulong Word)? UnpackWord(IrExpression value) => value switch
    {
        IrBinaryExpression { Operation: BinaryOperation.And, Left: IrBinaryExpression { Operation: BinaryOperation.ShiftLeft, Left: IrU64Literal { Value: 1 } } bit, Right: IrU64Literal word } => (bit, word.Value),
        IrBinaryExpression { Operation: BinaryOperation.ShiftLeft, Left: IrU64Literal { Value: 1 } } bit => (bit, ulong.MaxValue),
        _ => null
    };
}