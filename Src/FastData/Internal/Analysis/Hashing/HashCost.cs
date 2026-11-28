using System.Runtime.CompilerServices;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Internal.Analysis.Hashing;

/// <summary>Estimates how much work a hash does for one input, as a weighted operation count taken from its IR.</summary>
/// <remarks>Follows known length checks, using the costlier path for unknown branches and the largest constant step for other loops.</remarks>
internal static class HashCost
{
    internal const int OperationWeight = 1;
    internal const int MultiplyWeight = 3;
    private const double ReadWeight = 1;
    private const double BranchWeight = 1;
    private const double TableWeight = 2;
    private const double DivideWeight = 20;

    /// <summary>Estimates the cost of hashing an input of <paramref name="inputLength" /> encoded bytes.</summary>
    internal static double Estimate(HashProgram program, int inputLength) => Estimate(program.Function, inputLength, new int?[program.Function.VariableCount]);

    /// <summary>Estimates cost per key weighted by encoded length.</summary>
    internal static double EstimateAverage(HashProgram program, ReadOnlySpan<KeyValuePair<int, int>> lengths, int keyCount)
    {
        if (lengths.IsEmpty)
            return Estimate(program, 0);

        IrFunction function = program.Function;
        if (lengths.Length == 1 || !function.Body.Statements.Any(static statement => statement is IrIfStatement or IrLoopStatement))
            return Estimate(program, lengths[0].Key);

        int?[] values = new int?[function.VariableCount];
        double total = 0;
        foreach ((int length, int count) in lengths)
        {
            total += Estimate(function, length, values) * count;
            Array.Clear(values);
        }

        return total / keyCount;
    }

    private static double Estimate(IrFunction function, int inputLength, int?[] values)
    {
        if (function.Parameters.Count == 2 && function.Parameters[0].Type.ElementType == IrType.U8 && function.Parameters[1].Type == IrType.I32)
            values[1] = Math.Max(0, inputLength);

        return Block(function.Body, values, Math.Max(1, inputLength));
    }

    private static double Block(IrBlock block, int?[] values, int inputLength)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        double cost = 0;

        foreach (IrStatement statement in block.Statements)
        {
            cost += statement switch
            {
                IrAssignmentStatement assignment => Assignment(assignment, values),
                IrReturnStatement result => Value(result.Value),
                IrIfStatement branch => Value(branch.Condition) + BranchWeight + Branch(branch, values, inputLength),
                IrLoopStatement loop => Loop(loop, values, inputLength),
                IrBreakStatement or IrContinueStatement => 0,
                _ => throw new NotSupportedException($"Unsupported hash statement: {statement.GetType().Name}.")
            };
        }

        return cost;
    }

    private static double Assignment(IrAssignmentStatement assignment, int?[] values)
    {
        if (assignment.VariableId.Type == IrType.I32)
            values[assignment.VariableId.Value] = KnownI32(assignment.Value, values);

        return Value(assignment.Value);
    }

    private static double Branch(IrIfStatement branch, int?[] values, int inputLength)
    {
        switch (KnownCondition(branch.Condition, values))
        {
            case true:
                return Block(branch.IfTrue, values, inputLength);
            case false:
                return branch.IfFalse == null ? 0 : Block(branch.IfFalse, values, inputLength);
        }

        int?[] trueValues = (int?[])values.Clone();
        double trueCost = Block(branch.IfTrue, trueValues, inputLength);
        double falseCost = branch.IfFalse == null ? 0 : Block(branch.IfFalse, values, inputLength);

        for (int i = 0; i < values.Length; i++)
        {
            if (trueValues[i] != values[i])
                values[i] = null;
        }

        return Math.Max(trueCost, falseCost);
    }

    private static double Loop(IrLoopStatement loop, int?[] values, int inputLength)
    {
        double check = Value(loop.Condition) + BranchWeight;
        if (KnownCondition(loop.Condition, values) == false)
            return check;

        (int Variable, long Iterations, int Remaining)? extent = CountLoop(loop, values);
        int fallbackStep = PrepareLoopBody(loop.Body, values);
        double body = Block(loop.Body, (int?[])values.Clone(), inputLength);
        if (extent is not {} counted)
            return Math.Ceiling(inputLength / (double)fallbackStep) * (check + body);

        values[counted.Variable] = counted.Remaining;
        return check + (counted.Iterations * (check + body));
    }

    private static (int Variable, long Iterations, int Remaining)? CountLoop(IrLoopStatement loop, int?[] values)
    {
        if (loop.Condition is not IrBinaryExpression { Operation: BinaryOperation.GreaterThan or BinaryOperation.GreaterThanOrEqual, Left: IrVariableExpression read, Right: IrI32Literal limit } comparison || values[read.VariableId.Value] is not int initial)
            return null;

        // Every iteration must decrement the same variable by a constant step.
        int step = 0;

        foreach (IrStatement statement in loop.Body.Statements)
        {
            if (statement is not IrAssignmentStatement assignment)
                return null;

            if (assignment.VariableId != read.VariableId)
                continue;

            if (step != 0 || assignment.Value is not IrBinaryExpression
                {
                    Operation: BinaryOperation.Subtract,
                    Left: IrVariableExpression counter,
                    Right: IrI32Literal { Value: > 0 } decrement
                } || counter.VariableId != assignment.VariableId)
                return null;

            step = decrement.Value;
        }

        if (step == 0)
            return null;

        long first = (long)limit.Value + (comparison.Operation == BinaryOperation.GreaterThan ? 1 : 0);
        long iterations = 1 + ((initial - first) / step);
        long remaining = initial - (iterations * step);
        return remaining >= int.MinValue ? (read.VariableId.Value, iterations, (int)remaining) : null;
    }

    private static bool? KnownCondition(IrExpression expression, int?[] values)
    {
        if (expression is IrBoolLiteral constant)
            return constant.Value;

        if (expression is not IrBinaryExpression comparison || KnownI32(comparison.Left, values) is not int left || KnownI32(comparison.Right, values) is not int right)
            return null;

        return comparison.Operation switch
        {
            BinaryOperation.Equal => left == right,
            BinaryOperation.NotEqual => left != right,
            BinaryOperation.LessThan => left < right,
            BinaryOperation.LessThanOrEqual => left <= right,
            BinaryOperation.GreaterThan => left > right,
            BinaryOperation.GreaterThanOrEqual => left >= right,
            _ => null
        };
    }

    private static int? KnownI32(IrExpression expression, int?[] values)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();

        switch (expression)
        {
            case IrI32Literal literal:
                return literal.Value;
            case IrVariableExpression variable:
                return values[variable.VariableId.Value];
            case IrBinaryExpression { Operation: BinaryOperation.Add or BinaryOperation.Subtract } binary
                when KnownI32(binary.Left, values) is int left && KnownI32(binary.Right, values) is int right:
                long value = binary.Operation == BinaryOperation.Add ? (long)left + right : (long)left - right;
                return value is >= int.MinValue and <= int.MaxValue ? (int)value : null;
            default:
                return null;
        }
    }

    private static double Value(IrExpression expression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();

        switch (expression)
        {
            case IrLiteral or IrVariableExpression or IrDataExpression:
                return 0;
            case IrConversionExpression conversion:
                return Value(conversion.Operand);
            case IrIndexExpression index:
                return TableWeight + Value(index.Collection) + Value(index.Index);
            case IrLogicalExpression logical:
                return BranchWeight + Value(logical.Left) + Value(logical.Right);
            case IrFunctionCallExpression call:
                double cost = ReadWeight;

                foreach (IrExpression argument in call.Arguments)
                    cost += Value(argument);

                return cost;
            case IrBinaryExpression binary:
                double weight = binary.Operation switch
                {
                    BinaryOperation.Multiply => MultiplyWeight,
                    BinaryOperation.Divide or BinaryOperation.Modulo => DivideWeight,
                    _ => OperationWeight
                };

                return weight + Value(binary.Left) + Value(binary.Right);
            default:
                throw new NotSupportedException($"Unsupported hash value: {expression.GetType().Name}.");
        }
    }

    // Forget values that can change during the loop and find the largest constant step for the fallback estimate.
    private static int PrepareLoopBody(IrBlock block, int?[] values)
    {
        int step = 1;

        foreach (IrStatement statement in block.Statements)
        {
            switch (statement)
            {
                case IrAssignmentStatement assignment:
                    values[assignment.VariableId.Value] = null;
                    if (assignment.Value is IrBinaryExpression { Operation: BinaryOperation.Add or BinaryOperation.Subtract } binary)
                    {
                        if (binary.Right is IrI32Literal right && binary.Left is IrVariableExpression)
                            step = Math.Max(step, GetMagnitude(right.Value));
                        else if (binary.Left is IrI32Literal left && binary.Right is IrVariableExpression)
                            step = Math.Max(step, GetMagnitude(left.Value));
                    }

                    break;
                case IrIfStatement branch:
                    step = Math.Max(step, PrepareLoopBody(branch.IfTrue, values));

                    if (branch.IfFalse != null)
                        step = Math.Max(step, PrepareLoopBody(branch.IfFalse, values));

                    break;
                case IrLoopStatement loop:
                    step = Math.Max(step, PrepareLoopBody(loop.Body, values));
                    break;
            }
        }

        return step;
    }

    private static int GetMagnitude(int value) => value == int.MinValue ? int.MaxValue : Math.Abs(value);
}