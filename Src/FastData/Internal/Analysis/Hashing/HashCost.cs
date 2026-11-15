using System.Runtime.CompilerServices;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Internal.Analysis.Hashing;

/// <summary>Estimates how much work a hash does for one input, as a weighted operation count taken from its IR.</summary>
/// <remarks>
/// The estimate is static and target independent, so the same program always gets the same cost. Loops are assumed to walk the input: their trip count is the input length divided by the largest constant step found in the body. Both branches of a conditional are not taken at once, so the more
/// expensive one is counted.
/// </remarks>
internal static class HashCost
{
    private const double OperationWeight = 1;
    private const double ReadWeight = 1;
    private const double BranchWeight = 1;
    private const double TableWeight = 2;
    private const double MultiplyWeight = 3;
    private const double DivideWeight = 20;

    /// <summary>Estimates the cost of hashing an input of <paramref name="inputLength" /> encoded bytes.</summary>
    internal static double Estimate(HashProgram program, int inputLength) => Block(program.Function.Body, Math.Max(1, inputLength));

    private static double Block(IrBlock block, int inputLength)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        double cost = 0;

        foreach (IrStatement statement in block.Statements)
        {
            cost += statement switch
            {
                IrAssignmentStatement assignment => Value(assignment.Value),
                IrReturnStatement result => Value(result.Value),
                IrIfStatement branch => Value(branch.Condition) + BranchWeight + Math.Max(Block(branch.IfTrue, inputLength), branch.IfFalse == null ? 0 : Block(branch.IfFalse, inputLength)),
                IrLoopStatement loop => Math.Ceiling(inputLength / (double)GetStep(loop.Body)) * (Value(loop.Condition) + BranchWeight + Block(loop.Body, inputLength)),
                IrBreakStatement or IrContinueStatement => 0,
                _ => throw new NotSupportedException($"Unsupported hash statement: {statement.GetType().Name}.")
            };
        }

        return cost;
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

    /// <summary>Finds the largest constant a 32-bit variable is advanced by in a loop body. That is the number of input bytes one iteration consumes.</summary>
    private static int GetStep(IrBlock block)
    {
        int step = 1;

        foreach (IrStatement statement in block.Statements)
        {
            switch (statement)
            {
                case IrAssignmentStatement { Value: IrBinaryExpression { Operation: BinaryOperation.Add or BinaryOperation.Subtract } binary }:
                    if (binary.Right is IrI32Literal right && binary.Left is IrVariableExpression)
                        step = Math.Max(step, GetMagnitude(right.Value));
                    else if (binary.Left is IrI32Literal left && binary.Right is IrVariableExpression)
                        step = Math.Max(step, GetMagnitude(left.Value));

                    break;
                case IrIfStatement branch:
                    step = Math.Max(step, GetStep(branch.IfTrue));

                    if (branch.IfFalse != null)
                        step = Math.Max(step, GetStep(branch.IfFalse));

                    break;
                case IrLoopStatement loop:
                    step = Math.Max(step, GetStep(loop.Body));
                    break;
            }
        }

        return step;
    }

    private static int GetMagnitude(int value) => value == int.MinValue ? int.MaxValue : Math.Abs(value);
}