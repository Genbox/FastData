using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerTestHelper;

public sealed class IrOptimizerFunctionReductionTests
{
    public static TheoryData<string, IrFunction, IrExpression> GetSemiComplexExpressions()
    {
        IrVariableExpression x = Read(new IrVariableId(0, IrType.U32));
        IrVariableExpression y = Read(new IrVariableId(1, IrType.U32));
        IrVariableExpression b = Read(new IrVariableId(2, IrType.Bool));
        IrVariable[] parameters = [new IrVariable("x", IrType.U32), new IrVariable("y", IrType.U32), new IrVariable("b", IrType.Bool)];
        IrFunction Function(IrExpression value) => new IrFunction("Evaluate", value.Type, parameters, [], Block(Return(value)));

        return new TheoryData<string, IrFunction, IrExpression>
        {
            // Before: (x + 0) * 1 + (2 + 3)
            // After: x + 5
            { "ArithmeticChain", Function(Add(Multiply(Add(x, U32(0)), U32(1)), Add(U32(2), U32(3)))), Add(x, U32(5)) },

            // Before: (x > 3 && x > 5) ? true : false
            // After: x > 5
            { "RangeConditional", new IrFunction("Select", IrType.Bool, parameters, [], Block(new IrIfStatement(AndAlso(Greater(x, U32(3)), Greater(x, U32(5))), Block(Return(Bool(true))), Block(Return(Bool(false)))))), Greater(x, U32(5)) },

            // Before: (x ^ x) | (y & 0)
            // After: 0
            { "BitwiseMix", Function(Or(Xor(x, x), And(y, U32(0)))), U32(0) },

            // Before: (x << 0) + (0 >> (y & 31))
            // After: x
            { "ShiftMix", Function(Add(ShiftLeft(x, I32(0)), ShiftRight(U32(0), Convert(IrType.I32, And(y, U32(31)))))), x },

            // Before: (b && true) || false
            // After: b
            { "BooleanMix", Function(OrElse(AndAlso(b, Bool(true)), Bool(false))), b }
        };
    }

    [Fact]
    public async Task Simplify_CallArguments_ReducesArguments()
    {
        // Before: f(2 + 3, b && true)
        // After: f(5, b)
        IrFunctionId function = new IrFunctionId(0, IrType.I32);
        IrVariableExpression b = Read(new IrVariableId(0, IrType.Bool));
        IrExpression expression = Call(function, Add(I32(2), I32(3)), AndAlso(b, Bool(true)));

        await AssertOptimizedAsync(expression, Call(function, I32(5), b));
    }

    [Theory]
    [MemberData(nameof(GetSemiComplexExpressions))]
    public async Task Optimize_SemiComplexExpression_ReturnsReducedExpression(string name, IrFunction function, IrExpression expected) => await AssertFunctionOptimizedAsync(function, expected, name);

    [Fact]
    public async Task Optimize_ConditionalWithFalseElse_ReturnsAndAlso()
    {
        // Before: g ? b : false
        // After: g && b
        IrVariableExpression guard = Read(new IrVariableId(0, IrType.Bool));
        IrVariableExpression b = Read(new IrVariableId(1, IrType.Bool));
        IrFunction function = new IrFunction("Select", IrType.Bool, [new IrVariable("g", IrType.Bool), new IrVariable("b", IrType.Bool)], [], Block(new IrIfStatement(guard, Block(Return(b)), Block(Return(Bool(false))))));

        await AssertFunctionOptimizedAsync(function, AndAlso(guard, b));
    }

    [Fact]
    public async Task Optimize_ConditionalSelectingFalseOrTrue_ReturnsNegatedTest()
    {
        // Before: g ? false : true
        // After: !g
        IrVariableExpression guard = Read(new IrVariableId(0, IrType.Bool));
        IrFunction function = new IrFunction("Select", IrType.Bool, [new IrVariable("g", IrType.Bool)], [], Block(new IrIfStatement(guard, Block(Return(Bool(false))), Block(Return(Bool(true))))));

        await AssertFunctionOptimizedAsync(function, Not(guard));
    }

    [Fact]
    public async Task Optimize_ConditionalWithTrueThen_ReturnsOrElse()
    {
        // Before: g ? true : b
        // After: g || b
        IrVariableExpression guard = Read(new IrVariableId(0, IrType.Bool));
        IrVariableExpression b = Read(new IrVariableId(1, IrType.Bool));
        IrFunction function = new IrFunction("Select", IrType.Bool, [new IrVariable("g", IrType.Bool), new IrVariable("b", IrType.Bool)], [], Block(new IrIfStatement(guard, Block(Return(Bool(true))), Block(Return(b)))));

        await AssertFunctionOptimizedAsync(function, OrElse(guard, b));
    }

    [Fact]
    public async Task Optimize_ConditionalSelectingTrueOrFalse_ReturnsTest()
    {
        // Before: x > 0 ? true : false
        // After: x > 0
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression test = Greater(parameter, I32(0));
        IrFunction function = new IrFunction("Select", IrType.Bool, [new IrVariable("x", IrType.I32)], [], Block(new IrIfStatement(test, Block(Return(Bool(true))), Block(Return(Bool(false))))));

        await AssertFunctionOptimizedAsync(function, test);
    }

    [Fact]
    public async Task Optimize_ConditionalWithSameBranches_ReturnsBranchValue()
    {
        // Before: g ? x : x
        // After: x
        IrVariableExpression guard = Read(new IrVariableId(0, IrType.Bool));
        IrVariableExpression parameter = Read(new IrVariableId(1, IrType.I32));
        IrFunction function = new IrFunction("Select", IrType.I32, [new IrVariable("g", IrType.Bool), new IrVariable("x", IrType.I32)], [], Block(new IrIfStatement(guard, Block(Return(parameter)), Block(Return(parameter)))));

        await AssertFunctionOptimizedAsync(function, parameter);
    }
}