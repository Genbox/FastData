using System.Threading.Tasks;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

public sealed class IrOptimizerScalingTests
{
    // Left-deep chains this long previously took minutes and overflowed the stack.
    private const int Terms = 5000;

    [Fact(Timeout = 30000)]
    public async Task LongEqualityChainIsReducedQuickly()
    {
        // Before: x == 0 || x == 1 || ... (left-deep)
        // After: a balanced chain with the same truth table
        IrVariableExpression x = Read(new IrVariableId(0, IrType.U32));
        IrExpression chain = Equal(x, U32(0));
        for (uint i = 1; i < Terms; i++)
            chain = OrElse(chain, Equal(x, U32(i * 2)));

        IrFunction optimized = await Task.Run(() => Optimize(chain, IrType.U32), TestContext.Current.CancellationToken);
        IrInterpreter interpreter = new IrInterpreter(new IrProgram([optimized]));
        IrFunctionId id = new IrFunctionId(0, IrType.Bool);

        Assert.Equal(Bool(true), interpreter.Invoke(id, U32(0)));
        Assert.Equal(Bool(true), interpreter.Invoke(id, U32((Terms - 1) * 2)));
        Assert.Equal(Bool(false), interpreter.Invoke(id, U32(1)));
        Assert.Equal(Bool(false), interpreter.Invoke(id, U32(Terms * 2)));
        Assert.True(Depth(Value(optimized)) < 64);
    }

    [Fact(Timeout = 30000)]
    public async Task LongConjunctionOfDistinctVariablesIsReducedQuickly()
    {
        // Before: v0 < 5 && v1 < 5 && ... (left-deep)
        // After: a balanced chain with the same terms
        IrVariable[] parameters = new IrVariable[Terms];
        for (int i = 0; i < Terms; i++)
            parameters[i] = new IrVariable("v" + i, IrType.U32);

        IrExpression chain = Less(Read(new IrVariableId(0, IrType.U32)), U32(5));
        for (int i = 1; i < Terms; i++)
            chain = AndAlso(chain, Less(Read(new IrVariableId(i, IrType.U32)), U32(5)));

        IrFunction function = new IrFunction("Evaluate", IrType.Bool, parameters, [], Block(Return(chain)));
        IrFunction optimized = await Task.Run(() => IrOptimizer.Optimize(function), TestContext.Current.CancellationToken);
        IrInterpreter interpreter = new IrInterpreter(new IrProgram([optimized]));
        IrFunctionId id = new IrFunctionId(0, IrType.Bool);
        IrLiteral[] arguments = new IrLiteral[Terms];
        for (int i = 0; i < Terms; i++)
            arguments[i] = U32(4);

        Assert.Equal(Bool(true), interpreter.Invoke(id, arguments));
        arguments[Terms - 1] = U32(5);
        Assert.Equal(Bool(false), interpreter.Invoke(id, arguments));
        Assert.True(Depth(Value(optimized)) < 64);
    }

    [Fact]
    public void ChainDropsTermsAfterAnnihilator()
    {
        // Before: f(x) && x != 0 && x != 1 && ... && x != 31 && false && g(x) (left-deep)
        // After: f(x) && false, since the comparisons cannot change the result and g is never called
        IrVariableExpression x = Read(new IrVariableId(0, IrType.U32));
        IrExpression f = Call(new IrFunctionId(1, IrType.Bool), x);
        IrExpression g = Call(new IrFunctionId(2, IrType.Bool), x);
        IrExpression expression = f;
        for (uint i = 0; i < 32; i++)
            expression = AndAlso(expression, NotEqual(x, U32(i)));
        expression = AndAlso(AndAlso(expression, Bool(false)), g);

        IrExpression optimized = IrOptimizer.Simplify(expression);

        IrLogicalExpression logical = Assert.IsType<IrLogicalExpression>(optimized);
        Assert.Equal(LogicalOperation.AndAlso, logical.Operation);
        Assert.Same(f, logical.Left);
        Assert.Equal(Bool(false), logical.Right);
    }

    private static IrFunction Optimize(IrExpression value, IrType parameter)
        => IrOptimizer.Optimize(new IrFunction("Evaluate", value.Type, [new IrVariable("x", parameter)], [], Block(Return(value))));

    private static IrExpression Value(IrFunction function) => Assert.IsType<IrReturnStatement>(Assert.Single(function.Body.Statements)).Value;

    private static int Depth(IrExpression expression) => expression is IrLogicalExpression logical ? 1 + Math.Max(Depth(logical.Left), Depth(logical.Right)) : 0;
}