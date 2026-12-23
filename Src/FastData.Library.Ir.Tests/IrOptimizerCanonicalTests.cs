using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerTestHelper;

public sealed class IrOptimizerCanonicalTests
{
    [Fact]
    public async Task Optimize_CommutedAdditions_SharesOneTemporary()
    {
        // Before: return (x * 3 + y) * (y + x * 3)
        // After: temporary0 = x * 3 + y; return temporary0 * temporary0
        IrVariableId x = new IrVariableId(0, IrType.U32);
        IrVariableId y = new IrVariableId(1, IrType.U32);
        IrExpression product = Multiply(Read(x), U32(3));
        IrFunction function = new IrFunction("Square", IrType.U32, [new IrVariable("x", IrType.U32), new IrVariable("y", IrType.U32)], [],
            Block(Return(Multiply(Add(product, Read(y)), Add(Read(y), Multiply(Read(x), U32(3)))))));

        IrFunction optimized = IrOptimizer.Optimize(function);

        Assert.Single(optimized.Locals);
        IrReturnStatement result = Assert.IsType<IrReturnStatement>(optimized.Body.Statements[^1]);
        IrBinaryExpression square = Assert.IsType<IrBinaryExpression>(result.Value);
        Assert.Same(square.Left, square.Right);
        Assert.Equal(U32(49), new IrInterpreter(new IrProgram([optimized])).Invoke(new IrFunctionId(0, IrType.U32), U32(2), U32(1)));
        await VerifyFunctionAsync(function, optimized);
    }

    [Fact]
    public void Simplify_CommutedOperands_SharesOneNode()
    {
        // Before: (x * 3 + y) * (y + x * 3)
        // After: both additions are the same node.
        IrVariableExpression x = Read(new IrVariableId(0, IrType.U32));
        IrVariableExpression y = Read(new IrVariableId(1, IrType.U32));
        IrExpression expression = Multiply(Add(Multiply(x, U32(3)), y), Add(y, Multiply(x, U32(3))));

        IrBinaryExpression result = Assert.IsType<IrBinaryExpression>(IrOptimizer.Simplify(expression));
        Assert.Same(result.Left, result.Right);
    }

    [Fact]
    public async Task Simplify_FloatEqualityWithLeftConstant_MovesConstantRightAndKeepsNaNBehavior()
    {
        // Before: 1.0 == f and 1.0 != f
        // After: f == 1.0 and f != 1.0, with NaN unequal to every value.
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.F64));
        IrExpression equal = Equal(IrF64Literal.FromValue(1.0), parameter);
        IrExpression notEqual = NotEqual(IrF64Literal.FromValue(1.0), parameter);
        IrFunction function = new IrFunction("Compare", IrType.Bool, [new IrVariable("f", IrType.F64)], [], Block(Return(equal)));
        IrFunction negated = new IrFunction("Differ", IrType.Bool, [new IrVariable("f", IrType.F64)], [], Block(Return(notEqual)));
        IrProgram program = new IrProgram([IrOptimizer.Optimize(function), IrOptimizer.Optimize(negated)]);
        IrInterpreter interpreter = new IrInterpreter(program);
        IrFunctionId equalId = new IrFunctionId(0, IrType.Bool);
        IrFunctionId notEqualId = new IrFunctionId(1, IrType.Bool);

        Assert.Equal(Bool(false), interpreter.Invoke(equalId, IrF64Literal.FromValue(double.NaN)));
        Assert.Equal(Bool(true), interpreter.Invoke(notEqualId, IrF64Literal.FromValue(double.NaN)));
        Assert.Equal(Bool(true), interpreter.Invoke(equalId, IrF64Literal.FromValue(1.0)));
        Assert.Equal(Bool(false), interpreter.Invoke(notEqualId, IrF64Literal.FromValue(1.0)));
        Assert.Equal(Bool(false), interpreter.Invoke(equalId, IrF64Literal.FromValue(2.0)));

        await AssertOptimizedAsync(equal, Equal(parameter, IrF64Literal.FromValue(1.0)));
    }

    [Fact]
    public async Task Simplify_FloatOrderedComparison_IsNotSwapped()
    {
        // Before: 1.0 < f
        // After: unchanged, ordered floating-point comparisons are left alone.
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.F64));
        IrExpression expression = Less(IrF64Literal.FromValue(1.0), parameter);

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task Simplify_AddWithLeftConstant_MovesConstantRight()
    {
        // Before: 3U + x
        // After: x + 3U
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));

        await AssertOptimizedAsync(Add(U32(3), parameter), Add(parameter, U32(3)));
    }

    [Fact]
    public async Task Simplify_EqualityWithLeftConstant_MovesConstantRight()
    {
        // Before: 7 == x
        // After: x == 7
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));

        await AssertOptimizedAsync(Equal(I32(7), parameter), Equal(parameter, I32(7)));
    }

    [Fact]
    public async Task Simplify_OrderedComparisonWithLeftConstant_SwapsAndReverses()
    {
        // Before: 5 < x
        // After: x > 5
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));

        await AssertOptimizedAsync(Less(I32(5), parameter), Greater(parameter, I32(5)));
    }

    [Fact]
    public void Simplify_OverflowingSignedOperands_AreNotMerged()
    {
        // Before: ((a + b) + c) * (c + (a + b)), with signed a, b and c
        // After: unchanged order, since a + b can trap and so is not discardable.
        IrVariableExpression a = Read(new IrVariableId(0, IrType.I32));
        IrVariableExpression b = Read(new IrVariableId(1, IrType.I32));
        IrVariableExpression c = Read(new IrVariableId(2, IrType.I32));
        IrExpression expression = Multiply(Add(Add(a, b), c), Add(c, Add(a, b)));

        IrBinaryExpression result = Assert.IsType<IrBinaryExpression>(IrOptimizer.Simplify(expression));
        Assert.NotSame(result.Left, result.Right);
    }

    [Fact]
    public async Task Optimize_UnknownCallsInCommutedOperands_AreNotMerged()
    {
        // Before: (next() + y) * (y + next()), with unknown call effects
        // After: both calls and both additions are retained in their original order.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId next = builder.ExternalFunction("Next", new IrFunctionSignature(IrType.U64, []));
        IrFunctionBuilder function = builder.Function("Product", IrType.U64);
        IrVariableId y = function.Parameter("y", IrType.U64);
        function.Define(Block(Return(Multiply(Add(Call(next), Read(y)), Add(Read(y), Call(next))))));
        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        int calls = 0;
        IrInterpreter interpreter = new IrInterpreter(optimized, (_, _) => U64((ulong)++calls));

        // (1 + 10) * (10 + 2)
        Assert.Equal(U64(132), interpreter.Invoke(function.Id, U64(10)));
        Assert.Equal(2, calls);
        Assert.Empty(optimized.Resolve(function.Id).Locals);
        await VerifyProgramAsync(original, optimized);
    }
}