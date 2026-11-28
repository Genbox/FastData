using System.Collections.Generic;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static Genbox.FastData.Library.Ir.Building.IrFactory;

internal static class IrAffineReturnMap
{
    internal static IrBlock Rewrite(IrFunction function, IrBlock body)
    {
        IReadOnlyList<IrStatement> statements = body.Statements;
        int count = statements.Count;
        if (count is < 16 or > 256 || function.ReturnType != IrType.I32 || function.Locals.Count != 0 || function.Parameters.Count != 1 || function.Parameters[0].Type != IrType.I32 || statements[^1] is not IrReturnStatement { Value: IrI32Literal last } fallback)
            return body;

        IrVariableId index = new IrVariableId(0, IrType.I32);
        if (CaseValue(statements[0], index, 0) is not int first)
            return body;

        long difference = (long)last.Value - first;
        long step = difference / (count - 1);
        if (step * (count - 1) != difference)
            return body;

        for (int i = 1; i < count - 1; i++)
        {
            if (CaseValue(statements[i], index, i) != first + (i * step))
                return body;
        }

        // The product can exceed signed I32 even when the final key fits.
        IrExpression position = Convert(IrType.U32, Read(index));
        IrExpression key = Add(Multiply(position, U32(unchecked((uint)step))), U32(unchecked((uint)first)));
        return new IrBlock([If(GreaterOrEqual(position, U32((uint)(count - 1))), fallback), Return(Convert(IrType.I32, key))]);
    }

    private static int? CaseValue(IrStatement statement, IrVariableId index, int position) => statement is IrIfStatement
    {
        Condition: IrBinaryExpression
        {
            Operation: BinaryOperation.Equal,
            Left: IrVariableExpression input,
            Right: IrI32Literal label
        },
        IfTrue.Statements: [IrReturnStatement { Value: IrI32Literal key }],
        IfFalse: null
    } && input.VariableId == index && label.Value == position ? key.Value : null;
}