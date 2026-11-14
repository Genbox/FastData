using System.Threading.Tasks;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerTestHelper;

public sealed class IrOptimizerIrSpecificTests
{
    [Fact]
    public async Task ConstantBranchesAndBooleanSelectionReduceToTheirResult()
    {
        // Before: discard a false branch, then select true/false from a.
        // After: return a.
        IrVariableExpression a = Read(new IrVariableId(0, IrType.Bool));
        IrFunction function = new IrFunction("Select", IrType.Bool, [new IrVariable("a", IrType.Bool)], [],
            Block(If(Bool(false), Return(Bool(false))), new IrIfStatement(a, Block(Return(Bool(true))), Block(Return(Bool(false))))));
        IrFunction optimized = IrOptimizer.Optimize(function);
        Assert.Same(a, Assert.IsType<IrReturnStatement>(Assert.Single(optimized.Body.Statements)).Value);
        await VerifyFunctionAsync(function, optimized);
    }

    [Fact]
    public async Task LongLogicalChainsAreBalancedWithoutChangingTheirTruthFunction()
    {
        // Before: a left-deep sixteen-operand conjunction, beyond the default atom limit.
        // After: a balanced depth-four tree with the same truth function.
        IrVariable[] parameters = Enumerable.Range(0, 16).Select(i => new IrVariable("p" + i, IrType.Bool)).ToArray();
        IrExpression expression = Read(new IrVariableId(0, IrType.Bool));
        for (int i = 1; i < parameters.Length; i++) expression = AndAlso(expression, Read(new IrVariableId(i, IrType.Bool)));
        IrFunction function = new IrFunction("All", IrType.Bool, parameters, [], Block(Return(expression)));
        IrFunction optimized = IrOptimizer.Optimize(function);
        IrExpression result = Assert.IsType<IrReturnStatement>(Assert.Single(optimized.Body.Statements)).Value;
        int Depth(IrExpression value) => value is IrLogicalExpression logical ? 1 + Math.Max(Depth(logical.Left), Depth(logical.Right)) : 0;
        Assert.Equal(4, Depth(result));
        IrInterpreter interpreter = new IrInterpreter(new IrProgram([optimized]));
        Assert.Equal(Bool(true), interpreter.Invoke(new IrFunctionId(0, IrType.Bool), Enumerable.Repeat<IrLiteral>(Bool(true), 16).ToArray()));
        await VerifyFunctionAsync(function, optimized);
    }
}