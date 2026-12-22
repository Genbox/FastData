using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal static class IrShortAsciiPrefix
{
    internal static IrBlock Rewrite(IrBlock body, IrShortAsciiPrefixBuiltins builtins, IrExpressionReducer reducer, Func<IrType, IrVariableExpression> temporary)
    {
        List<IrStatement>? result = null;

        for (int index = 0; index < body.Statements.Count; index++)
        {
            IrStatement statement = body.Statements[index];

            if (IsRejection(statement, out IrIfStatement? guard))
            {
                List<IrExpression> terms = new List<IrExpression>();
                CollectAlternatives(guard.Condition, terms);
                int start = 0;

                for (int i = 0; i < terms.Count; i++)
                {
                    if (terms[i] is not IrBinaryExpression
                        {
                            Operation: BinaryOperation.Equal,
                            Left: IrFunctionCallExpression call,
                            Right: IrBoolLiteral { Value: false }
                        } || call.FunctionId != builtins.EqualsAt || call.Arguments is not [IrVariableExpression text, IrI32Literal { Value: 0 }, IrStringLiteral literal] || literal.Value.Length is < 1 or > 3 || !Ascii.IsValid(literal.Value))
                        continue;

                    result ??= new List<IrStatement>(body.Statements.Take(index));
                    AppendGuard(result, terms, start, i, guard.IfTrue);
                    AppendPrefix(result, builtins, reducer, temporary, text, literal.Value, guard.IfTrue);
                    start = i + 1;
                }

                if (start > 0)
                {
                    AppendGuard(result!, terms, start, terms.Count, guard.IfTrue);
                    continue;
                }
            }

            result?.Add(statement);
        }

        return result == null ? body : new IrBlock(result.ToArray());
    }

    private static void AppendPrefix(List<IrStatement> result, IrShortAsciiPrefixBuiltins builtins, IrExpressionReducer reducer, Func<IrType, IrVariableExpression> temporary, IrVariableExpression text, string fragment, IrBlock rejection)
    {
        // A preceding rejection leaves the cached length and the input variable unchanged on its surviving path.
        int firstGuard = result.Count;
        while (firstGuard > 0 && IsRejection(result[firstGuard - 1], out _))
            firstGuard--;

        IrVariableExpression length;
        bool canReadTwo = false;

        if (firstGuard > 0 && result[firstGuard - 1] is IrAssignmentStatement
            {
                Value: IrFunctionCallExpression { Arguments: [IrVariableExpression source] } lengthCall
            } lengthAssignment && lengthCall.FunctionId == builtins.Length && source.VariableId == text.VariableId)
        {
            length = Read(lengthAssignment.VariableId);
            if (fragment.Length == 1)
                canReadTwo = IrRangePropagation.AfterRejections(length, result.Skip(firstGuard).Cast<IrIfStatement>(), reducer).Min >= 2;
        }
        else
        {
            length = temporary(IrType.I32);
            result.Add(Assign(length.VariableId, Call(builtins.Length, text)));
        }

        // Range propagation will remove this guard when a dominating check already proves the minimum.
        result.Add(new IrIfStatement(Less(length, I32(fragment.Length)), rejection));

        if (fragment.Length >= 2 || canReadTwo)
        {
            // Overlap the final pair for a three-byte fragment so every read fits the guarded length.
            IrExpression mismatch = fragment.Length == 1 ? Xor(And(Call(builtins.ReadU16, text, I32(0)), U32(255)), U32(fragment[0])) : PairMismatch(0);
            if (fragment.Length == 3)
                mismatch = Or(mismatch, PairMismatch(1));

            result.Add(new IrIfStatement(NotEqual(mismatch, U32(0)), rejection));
            return;

            IrExpression PairMismatch(int offset)
            {
                uint expected = ((uint)fragment[offset + 1] << 8) | fragment[offset];
                return Xor(Call(builtins.ReadU16, text, I32(offset)), U32(expected));
            }
        }

        // Cache reads after the length guard so the mismatch remains a bitwise test, including on targets with checked indexing.
        IrExpression difference = U32(0);

        for (int i = 0; i < fragment.Length; i++)
        {
            IrVariableExpression unit = temporary(IrType.U32);
            result.Add(Assign(unit.VariableId, Convert(IrType.U32, Call(builtins.UnitAt, text, I32(i)))));
            IrExpression delta = Xor(unit, U32(fragment[i]));
            difference = i == 0 ? delta : Or(difference, delta);
        }

        result.Add(new IrIfStatement(NotEqual(difference, U32(0)), rejection));
    }

    private static bool IsRejection(IrStatement statement, [NotNullWhen(true)]out IrIfStatement? guard)
    {
        guard = statement as IrIfStatement;
        return guard is { IfFalse: null, IfTrue.Statements: [IrReturnStatement { Value: IrI32Literal { Value: -1 } }] };
    }

    private static void CollectAlternatives(IrExpression condition, List<IrExpression> terms)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();

        if (condition is IrLogicalExpression { Operation: LogicalOperation.OrElse } logical)
        {
            CollectAlternatives(logical.Left, terms);
            CollectAlternatives(logical.Right, terms);
        }
        else
            terms.Add(condition);
    }

    private static void AppendGuard(List<IrStatement> result, List<IrExpression> terms, int start, int end, IrBlock rejection)
    {
        if (start == end)
            return;

        IrExpression condition = terms[start];
        for (int i = start + 1; i < end; i++)
            condition = OrElse(condition, terms[i]);

        result.Add(new IrIfStatement(condition, rejection));
    }
}