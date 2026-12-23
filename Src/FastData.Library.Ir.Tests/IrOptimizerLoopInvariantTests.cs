using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerTestHelper;

public sealed class IrOptimizerLoopInvariantTests
{
    [Fact]
    public async Task Optimize_DivisionByUnknownDivisorInLoop_IsNotHoisted()
    {
        // Before: while (i < n) { acc = acc + ((a / b) ^ c); i = i + 1 }
        // After: the division traps when b is zero and the loop may not run, so it stays in the body.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Divide", IrType.U32);
        IrVariableId a = function.Parameter("a", IrType.U32);
        IrVariableId divisor = function.Parameter("b", IrType.U32);
        IrVariableId c = function.Parameter("c", IrType.U32);
        IrVariableId limit = function.Parameter("n", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId acc = function.Local("acc", IrType.U32);
        function.Define(Block(Assign(i, U32(0)), Assign(acc, U32(1)),
            While(Less(Read(i), Read(limit)), Assign(acc, Add(Read(acc), Xor(Divide(Read(a), Read(divisor)), Read(c)))), Assign(i, Add(Read(i), U32(1)))),
            Return(Read(acc))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        IrFunction result = optimized.Resolve(function.Id);
        Check(0u, 0u, false);
        Check(1u, 4u, false);
        Check(1u, 0u, true);

        Assert.Equal(original.Resolve(function.Id).Locals.Count, result.Locals.Count);
        Assert.True(Contains(Loop(result), BinaryOperation.Divide));
        await VerifyProgramAsync(original, optimized);

        void Check(uint n, uint b, bool traps) => AssertSameOutcome(original, optimized, function.Id, traps, U32(100), U32(b), U32(9), U32(n));
    }

    [Fact]
    public async Task Optimize_ExpressionReadingLoopAssignedVariable_IsNotHoisted()
    {
        // Before: while (i < n) { k = k + 1; acc = acc + ((k * 3) ^ b); i = i + 1 }
        // After: k changes in every iteration, so nothing moves out of the loop.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Variant", IrType.U32);
        IrVariableId b = function.Parameter("b", IrType.U32);
        IrVariableId limit = function.Parameter("n", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId k = function.Local("k", IrType.U32);
        IrVariableId acc = function.Local("acc", IrType.U32);
        function.Define(Block(Assign(i, U32(0)), Assign(k, U32(0)), Assign(acc, U32(0)),
            While(Less(Read(i), Read(limit)), Assign(k, Add(Read(k), U32(1))), Assign(acc, Add(Read(acc), Xor(Multiply(Read(k), U32(3)), Read(b)))), Assign(i, Add(Read(i), U32(1)))),
            Return(Read(acc))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        IrFunction result = optimized.Resolve(function.Id);
        Check(0u);
        Check(3u);

        Assert.Equal(original.Resolve(function.Id).Locals.Count, result.Locals.Count);
        Assert.False(Contains(Before(result), BinaryOperation.Multiply));
        Assert.True(Contains(Loop(result), BinaryOperation.Multiply));
        await VerifyProgramAsync(original, optimized);

        void Check(uint n) => Assert.Equal(new IrInterpreter(original).Invoke(function.Id, U32(8), U32(n)), new IrInterpreter(optimized).Invoke(function.Id, U32(8), U32(n)));
    }

    [Fact]
    public async Task Optimize_InvariantExpressionInLoopBody_IsHoisted()
    {
        // Before: i = 0; acc = 5; while (i < n) { acc = acc + ((a * 3) ^ b); i = i + 1 } return acc
        // After: t = (a * 3) ^ b is computed once before the loop and the body only adds t.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Hoist", IrType.U32);
        IrVariableId a = function.Parameter("a", IrType.U32);
        IrVariableId b = function.Parameter("b", IrType.U32);
        IrVariableId limit = function.Parameter("n", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId acc = function.Local("acc", IrType.U32);
        function.Define(Block(Assign(i, U32(0)), Assign(acc, U32(5)),
            While(Less(Read(i), Read(limit)), Assign(acc, Add(Read(acc), Xor(Multiply(Read(a), U32(3)), Read(b)))), Assign(i, Add(Read(i), U32(1)))),
            Return(Read(acc))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        IrFunction result = optimized.Resolve(function.Id);

        // (2 * 3) ^ 8 = 14
        Check(0u, 5u);
        Check(1u, 5u + 14u);
        Check(4u, 5u + (4u * 14u));

        Assert.Equal(original.Resolve(function.Id).Locals.Count + 1, result.Locals.Count);
        Assert.False(Contains(Loop(result), BinaryOperation.Multiply));
        Assert.True(Contains(Before(result), BinaryOperation.Multiply));
        await VerifyProgramAsync(original, optimized);

        void Check(uint n, uint expected)
        {
            Assert.Equal(U32(expected), new IrInterpreter(original).Invoke(function.Id, U32(2), U32(8), U32(n)));
            Assert.Equal(U32(expected), new IrInterpreter(optimized).Invoke(function.Id, U32(2), U32(8), U32(n)));
        }
    }

    [Fact]
    public async Task Optimize_InvariantExpressionInLoopCondition_IsHoisted()
    {
        // Before: i = 0; while (i < ((a * 3) ^ 6)) { i = i + 5 } return i
        // After: the bound is computed once before the loop and the condition compares against it.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Condition", IrType.U32);
        IrVariableId p = function.Parameter("a", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        function.Define(Block(Assign(i, U32(0)),
            While(Less(Read(i), Xor(Multiply(Read(p), U32(3)), U32(6))), Assign(i, Add(Read(i), U32(5)))),
            Return(Read(i))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        IrFunction result = optimized.Resolve(function.Id);

        // The bound is 6 for a = 0 and 15 for a = 3
        Check(0u, 10u);
        Check(3u, 15u);

        Assert.Equal(original.Resolve(function.Id).Locals.Count + 1, result.Locals.Count);
        Assert.False(Contains(Loop(result), BinaryOperation.Multiply));
        await VerifyProgramAsync(original, optimized);

        void Check(uint a, uint expected)
        {
            Assert.Equal(U32(expected), new IrInterpreter(original).Invoke(function.Id, U32(a)));
            Assert.Equal(U32(expected), new IrInterpreter(optimized).Invoke(function.Id, U32(a)));
        }
    }

    [Fact]
    public async Task Optimize_LoopThatRunsZeroTimes_DoesNotTrap()
    {
        // Before: while (i < n) { acc = acc + ((a / b) ^ c) + ((a * 3) ^ c); i = i + 1 }
        // After: the total (a * 3) ^ c is hoisted and the division, which traps for b = 0, stays in the body. n = 0 with b = 0 must not trap.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Zero", IrType.U32);
        IrVariableId a = function.Parameter("a", IrType.U32);
        IrVariableId divisor = function.Parameter("b", IrType.U32);
        IrVariableId c = function.Parameter("c", IrType.U32);
        IrVariableId limit = function.Parameter("n", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId acc = function.Local("acc", IrType.U32);
        function.Define(Block(Assign(i, U32(0)), Assign(acc, U32(1)),
            While(Less(Read(i), Read(limit)), Assign(acc, Add(Add(Read(acc), Xor(Divide(Read(a), Read(divisor)), Read(c))), Xor(Multiply(Read(a), U32(3)), Read(c)))), Assign(i, Add(Read(i), U32(1)))),
            Return(Read(acc))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        IrFunction result = optimized.Resolve(function.Id);
        Check(0u, 0u);
        Check(2u, 1u);

        Assert.Equal(original.Resolve(function.Id).Locals.Count + 1, result.Locals.Count);
        Assert.True(Contains(Loop(result), BinaryOperation.Divide));
        Assert.False(Contains(Loop(result), BinaryOperation.Multiply));
        await VerifyProgramAsync(original, optimized);

        void Check(uint n, uint b) => AssertSameOutcome(original, optimized, function.Id, false, U32(100), U32(b), U32(9), U32(n));
    }

    [Fact]
    public async Task Optimize_NestedLoops_HoistsToOutermostInvariantPosition()
    {
        // Before: while (j < m) { j = j + 1; i = 0; while (i < n) { i = i + 1; acc = acc + ((a * 3) ^ b) + ((j * 5) ^ a) } }
        // After: (a * 3) ^ b is computed before the outer loop, (j * 5) ^ a only changes with j and is computed before the inner loop.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Nested", IrType.U32);
        IrVariableId a = function.Parameter("a", IrType.U32);
        IrVariableId b = function.Parameter("b", IrType.U32);
        IrVariableId outer = function.Parameter("m", IrType.U32);
        IrVariableId inner = function.Parameter("n", IrType.U32);
        IrVariableId j = function.Local("j", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId acc = function.Local("acc", IrType.U32);
        function.Define(Block(Assign(j, U32(0)), Assign(acc, U32(7)),
            While(Less(Read(j), Read(outer)), Assign(j, Add(Read(j), U32(1))), Assign(i, U32(0)),
                While(Less(Read(i), Read(inner)), Assign(i, Add(Read(i), U32(1))),
                    Assign(acc, Add(Add(Read(acc), Xor(Multiply(Read(a), U32(3)), Read(b))), Xor(Multiply(Read(j), U32(5)), Read(a)))))),
            Return(Read(acc))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        IrFunction result = optimized.Resolve(function.Id);

        // With a = 2 and b = 8, (a * 3) ^ b is 14
        Check(0u, 3u);
        Check(2u, 0u);
        Check(2u, 3u);

        // The invariant of both loops is outside the outer loop. The one that depends on j is outside the inner loop only.
        IrLoopStatement outerLoop = Loop(result);
        Assert.True(Contains(Before(result), BinaryOperation.Multiply));
        Assert.False(Contains(Loop(outerLoop.Body), BinaryOperation.Multiply));
        Assert.Equal(1, Count(outerLoop.Body, BinaryOperation.Multiply));
        await VerifyProgramAsync(original, optimized);

        void Check(uint m, uint n)
        {
            uint reference = 7;

            for (uint x = 1; x <= m; x++)
            {
                for (uint y = 0; y < n; y++)
                    reference += 14 + ((x * 5) ^ 2);
            }

            Assert.Equal(U32(reference), new IrInterpreter(original).Invoke(function.Id, U32(2), U32(8), U32(m), U32(n)));
            Assert.Equal(U32(reference), new IrInterpreter(optimized).Invoke(function.Id, U32(2), U32(8), U32(m), U32(n)));
        }
    }

    [Fact]
    public async Task Optimize_PureCallInLoopWithUnknownEffects_IsNotHoisted()
    {
        // Before: while (i < n) { acc = acc + (total(a) ^ next(i)); i = i + 1 }, with next of unknown effects
        // After: next could change what total reads, so total stays in the loop and the calls keep their order.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId total = builder.ExternalFunction("Total", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionId next = builder.ExternalFunction("Next", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionBuilder function = builder.Function("Effects", IrType.U32);
        IrVariableId a = function.Parameter("a", IrType.U32);
        IrVariableId limit = function.Parameter("n", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId acc = function.Local("acc", IrType.U32);
        function.Define(Block(Assign(i, U32(0)), Assign(acc, U32(0)),
            While(Less(Read(i), Read(limit)), Assign(acc, Add(Read(acc), Xor(Call(total, Read(a)), Call(next, Read(i))))), Assign(i, Add(Read(i), U32(1)))),
            Return(Read(acc))));

        IrProgram original = builder.Build();
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = id => id == total ? IrFunctionEffects.Pure | IrFunctionEffects.Total : IrFunctionEffects.None };

        IrProgram optimized = IrOptimizer.Optimize(original, options);
        List<uint> expectedCalls = new List<uint>();
        List<uint> actualCalls = new List<uint>();
        IrLiteral expected = new IrInterpreter(original, (_, arguments) => Record(expectedCalls, arguments)).Invoke(function.Id, U32(4), U32(3));
        IrLiteral actual = new IrInterpreter(optimized, (_, arguments) => Record(actualCalls, arguments)).Invoke(function.Id, U32(4), U32(3));
        Assert.Equal(expected, actual);
        Assert.Equal(expectedCalls, actualCalls);
        Assert.Equal(original.Resolve(function.Id).Locals.Count, optimized.Resolve(function.Id).Locals.Count);
        await VerifyProgramAsync(original, optimized, options: options);
    }

    [Fact]
    public async Task Optimize_ShiftByVariableCountInLoop_IsNotHoisted()
    {
        // Before: while (i < n) { acc = acc + ((a << s) ^ c); i = i + 1 }
        // After: a count of 32 or more traps and the loop may not run, so the shift stays in the body.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Shift", IrType.U32);
        IrVariableId a = function.Parameter("a", IrType.U32);
        IrVariableId s = function.Parameter("s", IrType.I32);
        IrVariableId c = function.Parameter("c", IrType.U32);
        IrVariableId limit = function.Parameter("n", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId acc = function.Local("acc", IrType.U32);
        function.Define(Block(Assign(i, U32(0)), Assign(acc, U32(1)),
            While(Less(Read(i), Read(limit)), Assign(acc, Add(Read(acc), Xor(ShiftLeft(Read(a), Read(s)), Read(c)))), Assign(i, Add(Read(i), U32(1)))),
            Return(Read(acc))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        IrFunction result = optimized.Resolve(function.Id);
        Check(0u, 40, false);
        Check(2u, 3, false);
        Check(2u, 40, true);

        Assert.Equal(original.Resolve(function.Id).Locals.Count, result.Locals.Count);
        Assert.True(Contains(Loop(result), BinaryOperation.ShiftLeft));
        await VerifyProgramAsync(original, optimized);

        void Check(uint n, int count, bool traps) => AssertSameOutcome(original, optimized, function.Id, traps, U32(5), I32(count), U32(9), U32(n));
    }

    [Fact]
    public async Task Optimize_TotalCallInLoop_IsHoistedAndEvaluatedOnce()
    {
        // Before: while (i < n) { acc = acc + (total(a) ^ b); i = i + 1 }, with total a pure and total function
        // After: total(a) is computed once before the loop, even when the loop does not run.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId total = builder.ExternalFunction("Total", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionBuilder function = builder.Function("Total", IrType.U32);
        IrVariableId a = function.Parameter("a", IrType.U32);
        IrVariableId b = function.Parameter("b", IrType.U32);
        IrVariableId limit = function.Parameter("n", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId acc = function.Local("acc", IrType.U32);
        function.Define(Block(Assign(i, U32(0)), Assign(acc, U32(0)),
            While(Less(Read(i), Read(limit)), Assign(acc, Add(Read(acc), Xor(Call(total, Read(a)), Read(b)))), Assign(i, Add(Read(i), U32(1)))),
            Return(Read(acc))));

        IrProgram original = builder.Build();
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = _ => IrFunctionEffects.Pure | IrFunctionEffects.Total };

        IrProgram optimized = IrOptimizer.Optimize(original, options);
        Check(0u);
        Check(3u);

        Assert.Equal(original.Resolve(function.Id).Locals.Count + 1, optimized.Resolve(function.Id).Locals.Count);
        await VerifyProgramAsync(original, optimized, options: options);

        void Check(uint n)
        {
            List<uint> expectedCalls = new List<uint>();
            List<uint> actualCalls = new List<uint>();
            IrLiteral expected = new IrInterpreter(original, (_, arguments) => Record(expectedCalls, arguments)).Invoke(function.Id, U32(4), U32(1), U32(n));
            IrLiteral actual = new IrInterpreter(optimized, (_, arguments) => Record(actualCalls, arguments)).Invoke(function.Id, U32(4), U32(1), U32(n));
            Assert.Equal(expected, actual);
            Assert.Equal((int)n, expectedCalls.Count);
            Assert.Single(actualCalls);
        }
    }

    [Fact]
    public async Task Optimize_UnknownCallInLoop_IsNotHoisted()
    {
        // Before: while (i < n) { acc = acc + (next(a) ^ b); i = i + 1 }, with next of unknown effects
        // After: every iteration still calls next, once each and in order.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId next = builder.ExternalFunction("Next", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionBuilder function = builder.Function("Unknown", IrType.U32);
        IrVariableId a = function.Parameter("a", IrType.U32);
        IrVariableId b = function.Parameter("b", IrType.U32);
        IrVariableId limit = function.Parameter("n", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId acc = function.Local("acc", IrType.U32);
        function.Define(Block(Assign(i, U32(0)), Assign(acc, U32(0)),
            While(Less(Read(i), Read(limit)), Assign(acc, Add(Read(acc), Xor(Call(next, Read(a)), Read(b)))), Assign(i, Add(Read(i), U32(1)))),
            Return(Read(acc))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Check(0u);
        Check(3u);

        Assert.Equal(original.Resolve(function.Id).Locals.Count, optimized.Resolve(function.Id).Locals.Count);
        await VerifyProgramAsync(original, optimized);

        void Check(uint n)
        {
            List<uint> expectedCalls = new List<uint>();
            List<uint> actualCalls = new List<uint>();
            IrLiteral expected = new IrInterpreter(original, (_, arguments) => Record(expectedCalls, arguments)).Invoke(function.Id, U32(4), U32(1), U32(n));
            IrLiteral actual = new IrInterpreter(optimized, (_, arguments) => Record(actualCalls, arguments)).Invoke(function.Id, U32(4), U32(1), U32(n));
            Assert.Equal(expected, actual);
            Assert.Equal((int)n, actualCalls.Count);
            Assert.Equal(expectedCalls, actualCalls);
        }
    }

    private static IrLiteral Record(List<uint> calls, IReadOnlyList<IrLiteral> arguments)
    {
        uint x = ((IrU32Literal)arguments[0]).Value;
        calls.Add(x);
        return U32(unchecked((x * 7) + 3));
    }

    private static void AssertSameOutcome(IrProgram original, IrProgram optimized, IrFunctionId id, bool traps, params IrLiteral[] arguments)
    {
        if (traps)
        {
            Assert.ThrowsAny<Exception>(() => new IrInterpreter(original).Invoke(id, arguments));
            Assert.ThrowsAny<Exception>(() => new IrInterpreter(optimized).Invoke(id, arguments));
            return;
        }

        Assert.Equal(new IrInterpreter(original).Invoke(id, arguments), new IrInterpreter(optimized).Invoke(id, arguments));
    }

    private static IrLoopStatement Loop(IrFunction function) => Loop(function.Body);

    private static IrLoopStatement Loop(IrBlock block) => Assert.Single(block.Statements.OfType<IrLoopStatement>());

    // The statements that run before the first loop.
    private static IrBlock Before(IrFunction function)
    {
        List<IrStatement> result = new List<IrStatement>();

        foreach (IrStatement statement in function.Body.Statements)
        {
            if (statement is IrLoopStatement)
                break;

            result.Add(statement);
        }

        return new IrBlock(result.ToArray());
    }

    private static bool Contains(IrBlock block, BinaryOperation operation) => Count(block, operation) > 0;

    private static bool Contains(IrLoopStatement loop, BinaryOperation operation) => Count(loop.Condition, operation) + Count(loop.Body, operation) > 0;

    private static int Count(IrBlock block, BinaryOperation operation)
    {
        int count = 0;

        foreach (IrStatement statement in block.Statements)
        {
            count += statement switch
            {
                IrAssignmentStatement assignment => Count(assignment.Value, operation),
                IrReturnStatement value => Count(value.Value, operation),
                IrIfStatement branch => Count(branch.Condition, operation) + Count(branch.IfTrue, operation) + (branch.IfFalse == null ? 0 : Count(branch.IfFalse, operation)),
                IrLoopStatement loop => Count(loop.Condition, operation) + Count(loop.Body, operation),
                _ => 0
            };
        }

        return count;
    }

    private static int Count(IrExpression expression, BinaryOperation operation) => expression switch
    {
        IrBinaryExpression binary => (binary.Operation == operation ? 1 : 0) + Count(binary.Left, operation) + Count(binary.Right, operation),
        IrLogicalExpression logical => Count(logical.Left, operation) + Count(logical.Right, operation),
        IrConversionExpression conversion => Count(conversion.Operand, operation),
        IrFunctionCallExpression call => call.Arguments.Sum(x => Count(x, operation)),
        _ => 0
    };
}