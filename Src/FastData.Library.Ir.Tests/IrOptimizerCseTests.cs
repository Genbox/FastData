using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerTestHelper;

public sealed class IrOptimizerCseTests
{
    [Fact]
    public async Task Optimize_BalancedShortCircuitChain_KeepsReadOrder()
    {
        // Before: enabled && read(0) && ... && read(6), left-deep.
        // After: a balanced chain with the same guard and read order.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId read = builder.ExternalFunction("Read", new IrFunctionSignature(IrType.Bool, [IrType.I32]));
        IrFunctionBuilder function = builder.Function("All", IrType.Bool);
        IrVariableId guard = function.Parameter("enabled", IrType.Bool);
        IrExpression expression = Read(guard);

        for (int i = 0; i < 7; i++)
            expression = AndAlso(expression, Call(read, I32(i)));

        function.Define(Block(Return(expression)));
        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Check(false, 0);
        Check(true, 3);

        await VerifyProgramAsync(original, optimized);

        void Check(bool enabled, int expectedCalls)
        {
            List<int> calls = new List<int>();
            IrInterpreter interpreter = new IrInterpreter(optimized, (_, arguments) =>
            {
                int index = Assert.IsType<IrI32Literal>(arguments[0]).Value;
                calls.Add(index);
                return Bool(index < 2);
            });

            Assert.Equal(Bool(false), interpreter.Invoke(function.Id, Bool(enabled)));
            Assert.Equal(Enumerable.Range(0, expectedCalls), calls);
        }
    }

    [Fact]
    public async Task Optimize_StructurallyEqualPureCalls_MaterializesOnce()
    {
        // Before: (read() + 2) * (read() + 2)
        // After: materialize read() + 2 once, then square the temporary.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId read = builder.ExternalFunction("Read", new IrFunctionSignature(IrType.U64, []));
        IrFunctionBuilder function = builder.Function("Square", IrType.U64);
        function.Define(Block(Return(Multiply(Add(Call(read), U64(2)), Add(Call(read), U64(2))))));
        IrProgram original = builder.Build();
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = _ => IrFunctionEffects.Pure };

        IrProgram optimized = IrOptimizer.Optimize(original, options);
        int calls = 0;
        IrInterpreter interpreter = new IrInterpreter(optimized, (_, _) =>
        {
            calls++;
            return U64(5);
        });

        Assert.Equal(U64(49), interpreter.Invoke(function.Id));
        Assert.Equal(1, calls);
        Assert.Single(optimized.Resolve(function.Id).Locals);
        await VerifyProgramAsync(original, optimized, options: options);
    }

    [Fact]
    public async Task Optimize_CommonExpressionInLoopCondition_RecomputesOnEveryTest()
    {
        // Before: while (((index + 1) & 0xFFFF) * ((index + 1) & 0xFFFF) <= limit)
        // After: materialize (index + 1) & 0xFFFF at every test, including after continue.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Count", IrType.U32);
        IrVariableId limit = function.Parameter("limit", IrType.U32);
        IrVariableId index = function.Local("index", IrType.U32);
        IrVariableId count = function.Local("count", IrType.U32);
        IrExpression next = And(Add(Read(index), U32(1)), U32(0xFFFF));
        function.Define(Block(Assign(index, U32(0)), Assign(count, U32(0)),
            While(LessOrEqual(Multiply(next, next), Read(limit)),
                Assign(index, next), If(Equal(Read(index), U32(2)), new IrContinueStatement()),
                Assign(count, Add(Read(count), U32(1)))), Return(Read(count))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Assert.Equal(U32(3), new IrInterpreter(optimized).Invoke(function.Id, U32(16)));
        Assert.True(optimized.Resolve(function.Id).Locals.Count > 2);
        await VerifyProgramAsync(original, optimized);
    }

    [Fact]
    public async Task Optimize_CommonCallsInShortCircuit_ExecutesOnlyInsideGuard()
    {
        // Before: enabled && (read() + read() > 0)
        // After: read() is materialized once inside the enabled guard.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId read = builder.ExternalFunction("Read", new IrFunctionSignature(IrType.U64, []));
        IrFunctionBuilder function = builder.Function("Guarded", IrType.Bool);
        IrVariableId guard = function.Parameter("enabled", IrType.Bool);
        function.Define(Block(Return(AndAlso(Read(guard), Greater(Add(Call(read), Call(read)), U64(0))))));
        IrProgram original = builder.Build();
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = _ => IrFunctionEffects.Pure };

        IrProgram optimized = IrOptimizer.Optimize(original, options);
        Check(false, false, 0);
        Check(true, true, 1);

        await VerifyProgramAsync(original, optimized, options: options);

        void Check(bool enabled, bool expected, int expectedCalls)
        {
            int calls = 0;
            IrInterpreter interpreter = new IrInterpreter(optimized, (_, _) =>
            {
                calls++;
                return U64(5);
            });

            Assert.Equal(Bool(expected), interpreter.Invoke(function.Id, Bool(enabled)));
            Assert.Equal(expectedCalls, calls);
        }
    }

    [Fact]
    public async Task Optimize_UnknownCalls_KeepsIndependentEffects()
    {
        // Before: next() + next(), with unknown call effects
        // After: retain both calls and their independent results.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId next = builder.ExternalFunction("Next", new IrFunctionSignature(IrType.U64, []));
        IrFunctionBuilder function = builder.Function("Sum", IrType.U64);
        function.Define(Block(Return(Add(Call(next), Call(next)))));
        int calls = 0;
        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        IrInterpreter interpreter = new IrInterpreter(optimized, (_, _) => U64((ulong)++calls));
        Assert.Equal(U64(3), interpreter.Invoke(function.Id));
        Assert.Equal(2, calls);
        await VerifyProgramAsync(original, optimized);
    }
}