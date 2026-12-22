using System.Runtime.CompilerServices;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal static class IrSerialHashLoop
{
    internal static IrBlock Rewrite(IrBlock block, IrSerialHashReadBuiltins reads, Func<IrType, IrVariableExpression> temporary)
    {
        if (block.Statements is not
            [
                IrAssignmentStatement { Value: IrI32Literal { Value: 0 } } initializeOffset,
                IrAssignmentStatement { Value: IrU64Literal } initializeHash,
                IrLoopStatement
                {
                    Condition: IrBinaryExpression
                    {
                        Operation: BinaryOperation.LessThan,
                        Left: IrVariableExpression offset,
                        Right: IrVariableExpression length
                    },
                    Body.Statements:
                    [
                        IrAssignmentStatement { Value: IrBinaryExpression { Operation: BinaryOperation.ExclusiveOr } mix } updateHash,
                        IrAssignmentStatement
                        {
                            Value: IrBinaryExpression
                            {
                                Operation: BinaryOperation.Add,
                                Left: IrVariableExpression previousOffset,
                                Right: IrI32Literal { Value: 1 or 2 } step
                            }
                        } updateOffset
                    ]
                },
                ..
            ] || offset.VariableId != initializeOffset.VariableId || offset.VariableId != updateOffset.VariableId || offset.VariableId != previousOffset.VariableId || offset.VariableId == length.VariableId || updateHash.VariableId != initializeHash.VariableId || !IsMixer(mix.Left, updateHash.VariableId))
            return block;

        bool ignoreCase = mix.Right is IrBinaryExpression { Operation: BinaryOperation.Or };
        IrExpression scalar = mix.Right;

        if (ignoreCase)
        {
            ulong mask = step.Value == 1 ? 0x20UL : 0x2020UL;
            if (scalar is not IrBinaryExpression { Right: IrU64Literal fold } masked || fold.Value != mask)
                return block;

            scalar = masked.Left;
        }

        IrFunctionId read = step.Value == 1 ? reads.Byte : reads.Word;
        if (scalar is not IrConversionExpression { Operand: IrFunctionCallExpression call } || call.FunctionId != read || call.Arguments is not [IrVariableExpression input, IrVariableExpression index] || input.Type != IrType.ArrayOf(IrType.U8) || index.VariableId != offset.VariableId)
            return block;

        // The bounded tail does not update the induction variable, so its final value must be dead.
        IrStatement[] finish = block.Statements.Skip(3).ToArray();
        HashSet<int> used = new HashSet<int>();
        IrVariableUsage.Mentioned(new IrBlock(finish), used);
        if (used.Contains(offset.VariableId.Value))
            return block;

        bool isByte = step.Value == 1;
        IrVariableExpression limit;
        IrStatement[] fullBlock;

        if (isByte)
        {
            limit = temporary(IrType.I32);
            fullBlock =
            [
                Mix(ReadUnit(offset, read, 0x20)), Mix(ReadUnit(At(1), read, 0x20)),
                Mix(ReadUnit(At(2), read, 0x20)), Mix(ReadUnit(At(3), read, 0x20)),
                Assign(offset.VariableId, At(4))
            ];
        }
        else
        {
            IrVariableExpression pair = temporary(IrType.U64);
            limit = temporary(IrType.I32);
            fullBlock =
            [
                Assign(pair.VariableId, ReadUnit(offset, reads.DoubleWord, 0x20202020)),
                Mix(And(pair, U64(0xffff))), Mix(ShiftRight(pair, I32(16))),
                Assign(offset.VariableId, At(4))
            ];
        }

        IrStatement bulk = If(GreaterOrEqual(length, I32(4)),
            Assign(limit.VariableId, Subtract(length, I32(4))),
            While(LessOrEqual(offset, limit), fullBlock));

        List<IrStatement> tail = new List<IrStatement>();

        if (isByte)
        {
            IrVariableExpression remaining = temporary(IrType.I32);
            tail.Add(Assign(remaining.VariableId, Subtract(length, offset)));
            tail.Add(Mix(ReadUnit(offset, read, 0x20)));
            tail.Add(If(Greater(remaining, I32(1)), Mix(ReadUnit(At(1), read, 0x20))));
            tail.Add(If(Greater(remaining, I32(2)), Mix(ReadUnit(At(2), read, 0x20))));
        }
        else
        {
            // Standalone callers may supply a logical length ending inside a unit.
            tail.Add(Mix(ReadUnit(offset, read, 0x2020)));
            tail.Add(If(Greater(Subtract(length, offset), I32(2)), Mix(ReadUnit(At(2), read, 0x2020))));
        }

        return Block([initializeOffset, initializeHash, bulk, If(Less(offset, length), tail.ToArray()), .. finish]);

        IrExpression At(int delta) => Add(offset, I32(delta));
        IrStatement Mix(IrExpression unit) => Assign(updateHash.VariableId, Xor(mix.Left, unit));

        IrExpression ReadUnit(IrExpression position, IrFunctionId function, ulong foldMask)
        {
            IrExpression value = Convert(IrType.U64, Call(function, input, position));
            return ignoreCase ? Or(value, U64(foldMask)) : value;
        }
    }

    private static bool IsMixer(IrExpression expression, IrVariableId hash)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (expression.Type != IrType.U64)
            return false;

        return expression switch
        {
            IrU64Literal => true,
            IrVariableExpression variable => variable.VariableId == hash,
            IrBinaryExpression { Operation: BinaryOperation.ShiftLeft or BinaryOperation.ShiftRight } shift =>
                shift.Right is IrI32Literal { Value: >= 0 and < 64 } && IsMixer(shift.Left, hash),
            IrBinaryExpression
            {
                Operation: BinaryOperation.Add or BinaryOperation.Subtract or BinaryOperation.Multiply or BinaryOperation.And or BinaryOperation.Or or BinaryOperation.ExclusiveOr
            } binary => IsMixer(binary.Left, hash) && IsMixer(binary.Right, hash),
            _ => false
        };
    }
}