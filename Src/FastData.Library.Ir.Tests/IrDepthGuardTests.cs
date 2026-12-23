using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

/// <summary>Expressions are trees, so a deep one must fail with a catchable exception instead of overflowing the stack and killing the process.</summary>
public sealed class IrDepthGuardTests
{
    private const int Depth = 200_000;

    // Fixed stack size, so the outcome does not depend on the test runner's thread.
    private const int StackSize = 1024 * 1024;

    internal static void AssertCompletesOrGuards(Action action)
    {
        Exception? error = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                error = exception;
            }
        }, StackSize);

        thread.Start();
        thread.Join();

        if (error != null)
            Assert.IsType<InsufficientExecutionStackException>(error);
    }

    [Fact]
    public void Invoke_DeepExpression_CompletesOrThrowsCatchably()
    {
        IrFunction function = DeepFunction();

        AssertCompletesOrGuards(() =>
        {
            IrInterpreter interpreter = new IrInterpreter(new IrProgram([function]));
            interpreter.Invoke(new IrFunctionId(0, IrType.U32), U32(1));
        });
    }

    [Fact]
    public void Optimize_DeepFunction_CompletesOrThrowsCatchably()
    {
        IrFunction function = DeepFunction();
        AssertCompletesOrGuards(() => IrOptimizer.Optimize(function));
    }

    [Fact]
    public void Optimize_ProgramWithDeepFunction_CompletesOrThrowsCatchably()
    {
        IrFunction function = DeepFunction();

        AssertCompletesOrGuards(() => IrOptimizer.Optimize(new IrProgram([function])));
    }

    [Fact]
    public void SimplifyAndInvoke_ShallowExpression_IsUnaffectedByGuard()
    {
        IrVariableExpression x = Read(new IrVariableId(0, IrType.U32));
        IrExpression sum = x;

        for (int i = 1; i < 500; i++)
            sum = Add(sum, x);

        AssertCompletesOrGuards(() => IrOptimizer.Simplify(sum));

        IrFunction function = new IrFunction("Evaluate", IrType.U32, [new IrVariable("x", IrType.U32)], [], Block(Return(sum)));
        IrLiteral result = new IrInterpreter(new IrProgram([function])).Invoke(new IrFunctionId(0, IrType.U32), U32(2));

        Assert.Equal(U32(1000), result);
    }

    [Fact]
    public void Simplify_DeepExpression_CompletesOrThrowsCatchably()
    {
        IrExpression expression = DeepSum();
        AssertCompletesOrGuards(() => IrOptimizer.Simplify(expression));
    }

    // Built iteratively: x + x + x + ... (left-deep).
    private static IrExpression DeepSum()
    {
        IrVariableExpression x = Read(new IrVariableId(0, IrType.U32));
        IrExpression sum = x;

        for (int i = 1; i < Depth; i++)
            sum = Add(sum, x);

        return sum;
    }

    private static IrFunction DeepFunction() => new IrFunction("Evaluate", IrType.U32, [new IrVariable("x", IrType.U32)], [], Block(Return(DeepSum())));
}