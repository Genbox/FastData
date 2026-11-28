using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal static class IrDenseRankTable
{
    private const int MinimumEntries = 16;
    private const int MaximumEntries = 256;
    private const int MaximumSpanPerEntry = 4;

    internal static IrBlock Rewrite(IrBlock body, IrOptimizationContext context, Func<IrType, IrVariableExpression> temporary)
    {
        IReadOnlyList<IrStatement> statements = body.Statements;
        if (statements.Count <= MinimumEntries || statements[^1] is not IrReturnStatement { Value: IrI32Literal { Value: -1 } } miss)
            return body;

        // Work backwards so earlier guards and their evaluation order stay intact.
        Dictionary<int, int> slots = new Dictionary<int, int>();
        HashSet<int> ranks = new HashSet<int>();
        IrVariableExpression? key = null;
        int minimum = int.MaxValue;
        int maximum = int.MinValue;
        int highestRank = -1;
        int start = statements.Count - 1;
        while (start > 0 && statements[start - 1] is IrIfStatement
               {
                   Condition: IrBinaryExpression
                   {
                       Operation: BinaryOperation.Equal,
                       Left: IrVariableExpression input,
                       Right: IrI32Literal label
                   },
                   IfTrue.Statements: [IrReturnStatement { Value: IrI32Literal { Value: >= 0 } rank }],
                   IfFalse: null
               } && input.Type == IrType.I32 && (key == null || key.VariableId == input.VariableId))
        {
            if (slots.Count == MaximumEntries || !slots.TryAdd(label.Value, rank.Value) || !ranks.Add(rank.Value))
                return body;

            key = input;
            minimum = Math.Min(minimum, label.Value);
            maximum = Math.Max(maximum, label.Value);
            highestRank = Math.Max(highestRank, rank.Value);
            start--;
        }

        int count = slots.Count;
        if (key == null || count < MinimumEntries || highestRank >= count)
            return body;

        long extent = (long)maximum - minimum;
        int maximumSpan = MaximumSpanPerEntry * count;
        int shift = 0;
        if (extent >= maximumSpan)
        {
            uint offsetBits = 0;
            foreach (int label in slots.Keys)
                offsetBits |= (uint)((long)label - minimum);

            shift = BitOperations.TrailingZeroCount(offsetBits);
            extent >>= shift;
            if (extent >= maximumSpan)
                return body;
        }

        int span = (int)extent + 1;
        bool holesCovered = context.Options.ConditionalLookup is { MembershipOnly: true } && shift != 0 && span <= 64 && span > count && GuardsCoverHoles(statements, start, key, slots, minimum, span, shift, context);

        // Unsigned subtraction puts both sides of the signed interval outside the table span.
        List<IrStatement> rewritten = new List<IrStatement>(statements.Take(start));
        IrVariableExpression offset = temporary(IrType.U32);
        rewritten.Add(Assign(offset.VariableId, Subtract(Convert(IrType.U32, key), U32(unchecked((uint)minimum)))));
        if (shift != 0)
        {
            // Rotate the low bits above the table index so a single check rejects misaligned inputs too.
            IrExpression rotated = Or(ShiftRight(offset, I32(shift)), ShiftLeft(offset, I32(32 - shift)));
            rewritten.Add(Assign(offset.VariableId, rotated));
        }

        rewritten.Add(If(GreaterOrEqual(offset, U32((uint)span)), miss));
        if (holesCovered)
        {
            rewritten.Add(Return(I32(0)));
            return new IrBlock(rewritten.ToArray());
        }

        // In a complete ordered map, the normalized input is already its rank.
        IrExpression index = Convert(IrType.I32, offset);
        IrExpression rankResult = index;
        if (span != count || slots.Any(entry => entry.Value != (((long)entry.Key - minimum) >> shift)))
        {
            // Store rank + 1 so zero-initialized holes produce the existing -1 miss value.
            IrLiteral table;
            if (count <= byte.MaxValue)
            {
                byte[] entries = new byte[span];
                foreach ((int label, int rank) in slots)
                    entries[(int)(((long)label - minimum) >> shift)] = (byte)(rank + 1);

                table = new IrPackedArrayLiteral<byte>(entries);
            }
            else
            {
                ushort[] entries = new ushort[span];
                foreach ((int label, int rank) in slots)
                    entries[(int)(((long)label - minimum) >> shift)] = (ushort)(rank + 1);

                table = new IrPackedArrayLiteral<ushort>(entries);
            }

            rankResult = Subtract(Convert(IrType.I32, Index(table, index)), I32(1));
        }

        rewritten.Add(Return(rankResult));
        return new IrBlock(rewritten.ToArray());
    }

    private static bool GuardsCoverHoles(IReadOnlyList<IrStatement> statements, int start, IrVariableExpression key, Dictionary<int, int> slots, int minimum, int span, int shift, IrOptimizationContext context)
    {
        if (start == 0)
            return false;

        List<IrIfStatement> guards = new List<IrIfStatement>(start);
        for (int i = 0; i < start; i++)
        {
            if (statements[i] is not IrIfStatement { IfFalse: null, IfTrue.Statements: [IrReturnStatement { Value: IrI32Literal { Value: -1 } }] } guard)
                return false;

            guards.Add(guard);
        }

        IrExpressionReducer reducer = new IrExpressionReducer(context);
        for (int position = 0; position < span; position++)
        {
            int value = (int)(minimum + ((long)position << shift));
            if (slots.ContainsKey(value))
                continue;

            IrI32Literal literal = I32(value);
            Dictionary<IrExpression, IrExpression> memo = new Dictionary<IrExpression, IrExpression>(ReferenceEqualityComparer.Instance);
            if (!guards.Exists(guard => reducer.Visit(IrVariableUsage.Substitute(guard.Condition, node => node is IrVariableExpression input && input.VariableId == key.VariableId ? literal : null, memo)) is IrBoolLiteral { Value: true }))
                return false;
        }

        return true;
    }
}