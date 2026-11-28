using System.Collections.Generic;
using System.Linq;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Optimization;

using static IrFactory;

internal static class IrCountedLoopExit
{
    internal static IrFunction Seed(IrFunction function)
    {
        IReadOnlyList<IrStatement> statements = function.Body.Statements;
        int loopIndex = 0;
        while (loopIndex < statements.Count && statements[loopIndex] is IrAssignmentStatement)
            loopIndex++;

        if (loopIndex == statements.Count || statements[loopIndex] is not IrLoopStatement loop || loop.Condition is not IrBinaryExpression
            {
                Operation: BinaryOperation.LessThan or BinaryOperation.LessThanOrEqual,
                Left: IrVariableExpression induction,
                Right: IrI32Literal bound
            } condition || induction.Type != IrType.I32)
            return function;

        IrVariableId counter = induction.VariableId;
        IrAssignmentStatement? initializer = statements.Take(loopIndex).OfType<IrAssignmentStatement>().LastOrDefault(assignment => assignment.VariableId == counter);
        if (initializer?.Value is not IrI32Literal start)
            return function;

        // Every completed iteration must perform exactly one update at the backedge.
        IReadOnlyList<IrStatement> body = loop.Body.Statements;
        if (body.Count == 0 || body[^1] is not IrAssignmentStatement update || update.VariableId != counter || body.Take(body.Count - 1).Any(statement => statement is not IrAssignmentStatement assignment || assignment.VariableId == counter) || PositiveStep(update.Value, counter) is not int step)
            return function;

        long last = (long)bound.Value - (condition.Operation == BinaryOperation.LessThan ? 1 : 0);
        long iterations = start.Value <= last ? ((last - start.Value) / step) + 1 : 0;
        long exit = start.Value + (iterations * step);
        if (exit > int.MaxValue)
            return function;

        // Keep the loop and all its evaluations. Only expose the counter on normal exit.
        IrBlock rewritten = new IrBlock([..statements.Take(loopIndex + 1), Assign(counter, I32((int)exit)), ..statements.Skip(loopIndex + 1)]);
        return new IrFunction(function.Name, function.ReturnType, function.Parameters, function.Locals, rewritten);
    }

    private static int? PositiveStep(IrExpression expression, IrVariableId counter)
    {
        if (expression is IrBinaryExpression
            {
                Operation: BinaryOperation.Add,
                Left: IrVariableExpression current,
                Right: IrI32Literal { Value: > 0 } step
            } && current.VariableId == counter)
            return step.Value;

        return expression is IrConversionExpression
        {
            Conversion: ConversionKind.Numeric,
            Operand: IrBinaryExpression
            {
                Operation: BinaryOperation.Add,
                Left: IrConversionExpression { Conversion: ConversionKind.Numeric, Operand: IrVariableExpression original } wrapped,
                Right: IrU32Literal { Value: > 0 and <= int.MaxValue } unsignedStep
            }
        } conversion && conversion.Type == IrType.I32 && wrapped.Type == IrType.U32 && original.VariableId == counter ? (int)unsignedStep.Value : null;
    }
}