using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal static class IrBitmapCursor
{
    private const int SingleWordPositionsPerEntry = 4;
    private const int MultiWordPositionsPerEntry = 8;

    internal static IrBlock Rewrite(IrBlock body, IrOptimizationContext context, IrFunctionId trailingZeroCount, Func<IrType, IrVariableExpression> temporary)
    {
        if (body.Statements is not
            [
                IrAssignmentStatement initialize,
                IrLoopStatement
                {
                    Condition: IrBinaryExpression { Operation: BinaryOperation.LessThanOrEqual, Left: IrVariableExpression position, Right: IrI64Literal last },
                    Body.Statements:
                    [
                        IrIfStatement { Condition: var occupied, IfTrue.Statements: [IrReturnStatement { Value: IrVariableExpression found }], IfFalse: null },
                        IrAssignmentStatement advance
                    ]
                } scan,
                IrReturnStatement { Value: IrI64Literal { Value: -1 } } miss
            ] || last.Value is < 0 or >= int.MaxValue || found.VariableId != position.VariableId || !IsIncrement(initialize, position.VariableId) || !IsIncrement(advance, position.VariableId) || !TryMatchWord(occupied, position.VariableId, out IrIndexExpression? word, out bool wraps))
            return body;

        IrArrayLiteralBase? words = word.Collection switch
        {
            IrArrayLiteralBase literal => literal,
            IrDataExpression data => context.GetDataValue(data.DataId) as IrArrayLiteralBase,
            _ => null
        };

        int lastWord = (int)(last.Value >> 6);
        int lastBit = (int)(last.Value & 63);
        int positionsPerEntry = lastWord == 0 ? SingleWordPositionsPerEntry : MultiWordPositionsPerEntry;

        // A padded tail cannot return a slot past the cursor bound.
        if (words == null || words.Count <= lastWord || (wraps && (words.Count != 1 || lastWord != 0)) || words.ElementAt(lastWord) is not IrU64Literal tail || tail.Value >> lastBit > 1 || !IsSparse(words, lastWord + 1, (int)((last.Value + 1) / positionsPerEntry)))
            return body;

        IrExpression offset = Convert(IrType.U64, position);
        IrVariableExpression remaining = temporary(IrType.U64);
        List<IrStatement> search = new List<IrStatement>();
        IrVariableExpression? wordIndex = lastWord > 0 ? temporary(IrType.I32) : null;
        if (wordIndex != null)
            search.Add(Assign(wordIndex.VariableId, Convert(IrType.I32, ShiftRight(offset, I32(6)))));

        // The suffix is aligned to the cursor, so the bit count is a distance from the current position.
        IrExpression first = wordIndex == null ? words.ElementAt(0) : Index(word.Collection, wordIndex);
        search.Add(Assign(remaining.VariableId, ShiftRight(first, Convert(IrType.I32, And(offset, U64(63))))));
        search.Add(If(NotEqual(remaining, U64(0)), Return(Add(position, CountZeros()))));

        if (wordIndex != null)
        {
            IrStatement nextWord = Assign(wordIndex.VariableId, Add(wordIndex, I32(1)));
            IrExpression wordStart = Convert(IrType.I64, ShiftLeft(Convert(IrType.U64, wordIndex), I32(6)));
            search.Add(nextWord);
            search.Add(While(LessOrEqual(wordIndex, I32(lastWord)),
                Assign(remaining.VariableId, Index(word.Collection, wordIndex)),
                If(NotEqual(remaining, U64(0)), Return(Add(wordStart, CountZeros()))),
                nextWord));
        }

        search.Add(miss);

        // Retain the checked initial increment and the original scan outside the bounded fast path.
        // In particular, direct calls with a negative cursor keep their existing behavior.
        return Block(initialize, If(LessOrEqual(offset, U64((ulong)last.Value)), search.ToArray()), scan, miss);

        IrExpression CountZeros() => Convert(IrType.I64, Call(trailingZeroCount, remaining));
    }

    private static bool IsSparse(IrArrayLiteralBase words, int count, int populationLimit)
    {
        // Stop counting once the bitmap exceeds the population budget.
        ReadOnlySpan<ulong> packed = words is IrPackedArrayLiteral<ulong> literal ? literal.AsSpan() : [];

        for (int i = 0; i < count; i++)
        {
            ulong word = packed.IsEmpty ? ((IrU64Literal)words.ElementAt(i)).Value : packed[i];
            populationLimit -= BitOperations.PopCount(word);
            if (populationLimit < 0)
                return false;
        }

        return true;
    }

    private static bool IsIncrement(IrAssignmentStatement assignment, IrVariableId position) => assignment.VariableId == position && assignment.Value is IrBinaryExpression { Operation: BinaryOperation.Add, Left: IrVariableExpression previous, Right: IrI64Literal { Value: 1 } } && previous.VariableId == position;

    private static bool TryMatchWord(IrExpression occupied, IrVariableId position, [NotNullWhen(true)]out IrIndexExpression? word, out bool wraps)
    {
        word = null;
        wraps = false;
        if (occupied is not IrBinaryExpression
            {
                Operation: BinaryOperation.NotEqual,
                Right: IrU64Literal { Value: 0 },
                Left: IrBinaryExpression
                {
                    Operation: BinaryOperation.And,
                    Left: IrIndexExpression
                    {
                        Type: var type, Index: IrConversionExpression
                        {
                            Conversion: ConversionKind.Numeric,
                            Operand: IrBinaryExpression { Operation: BinaryOperation.ShiftRight, Left: var bucketOffset, Right: IrI32Literal { Value: 6 } }
                        }
                    } index,
                    Right: IrBinaryExpression
                    {
                        Operation: BinaryOperation.ShiftLeft,
                        Left: IrU64Literal { Value: 1 },
                        Right: IrConversionExpression { Conversion: ConversionKind.Numeric, Operand: var bitOffset }
                    }
                }
            } || type != IrType.U64 || !IsWithinWord(bitOffset, position))
            return false;

        wraps = IsWithinWord(bucketOffset, position);
        if (!wraps && !IsUnsignedPosition(bucketOffset, position))
            return false;

        word = index;
        return true;
    }

    private static bool IsWithinWord(IrExpression expression, IrVariableId position) => expression is IrBinaryExpression { Operation: BinaryOperation.And, Left: var offset, Right: IrU64Literal { Value: 63 } } && IsUnsignedPosition(offset, position);

    private static bool IsUnsignedPosition(IrExpression expression, IrVariableId position) => expression is IrConversionExpression { Conversion: ConversionKind.Numeric, Operand: IrVariableExpression variable } && expression.Type == IrType.U64 && variable.VariableId == position;
}