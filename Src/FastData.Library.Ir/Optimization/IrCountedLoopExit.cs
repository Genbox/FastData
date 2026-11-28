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

        if (GetExtent(loop.Body, condition, counter, start.Value, bound.Value) is not {} extent)
            return function;

        // Keep the loop and all its evaluations. Only expose the counter on normal exit.
        IrBlock rewritten = new IrBlock([..statements.Take(loopIndex + 1), Assign(counter, I32(extent.Exit)), ..statements.Skip(loopIndex + 1)]);
        return new IrFunction(function.Name, function.ReturnType, function.Parameters, function.Locals, rewritten);
    }

    // The bound must stay fixed and every completed iteration must update the counter exactly once.
    internal static (long Iterations, int Exit)? GetExtent(IrBlock body, IrBinaryExpression condition, IrVariableId counter, int start, int bound)
    {
        bool ascending = condition.Operation is BinaryOperation.LessThan or BinaryOperation.LessThanOrEqual;
        if (!ascending && condition.Operation is not (BinaryOperation.GreaterThan or BinaryOperation.GreaterThanOrEqual))
            return null;

        if (condition.Right is not (IrI32Literal or IrVariableExpression))
            return null;

        int step = 0;
        foreach (IrStatement statement in body.Statements)
        {
            if (statement is not IrAssignmentStatement assignment || (condition.Right is IrVariableExpression limit && assignment.VariableId == limit.VariableId))
                return null;

            if (assignment.VariableId != counter)
                continue;

            if (step != 0 || GetStep(assignment.Value, counter, ascending) is not int increment)
                return null;

            step = increment;
        }

        if (step == 0)
            return null;

        long distance = ascending ? (long)bound - start : (long)start - bound;
        if (condition.Operation is BinaryOperation.LessThan or BinaryOperation.GreaterThan)
            distance--;

        long iterations = distance < 0 ? 0 : 1 + (distance / step);
        long exit = ascending ? start + (iterations * step) : start - (iterations * step);
        return exit is >= int.MinValue and <= int.MaxValue ? (iterations, (int)exit) : null;
    }

    private static int? GetStep(IrExpression expression, IrVariableId counter, bool ascending)
    {
        BinaryOperation operation = ascending ? BinaryOperation.Add : BinaryOperation.Subtract;
        if (expression is IrBinaryExpression { Left: IrVariableExpression current, Right: IrI32Literal { Value: > 0 } step } increment && increment.Operation == operation && current.VariableId == counter)
            return step.Value;

        return expression is IrConversionExpression
        {
            Conversion: ConversionKind.Numeric,
            Operand: IrBinaryExpression
            {
                Left: IrConversionExpression { Conversion: ConversionKind.Numeric, Operand: IrVariableExpression original } wrapped,
                Right: IrU32Literal { Value: > 0 and <= int.MaxValue } unsignedStep
            } update
        } conversion && update.Operation == operation && conversion.Type == IrType.I32 && wrapped.Type == IrType.U32 && original.VariableId == counter ? (int)unsignedStep.Value : null;
    }
}