using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerTestHelper;

public sealed class IrOptimizerDataflowTests
{
    [Fact]
    public async Task Optimize_ConstantAssignedToParameter_PropagatesConstant()
    {
        // Before: p = 7; return p + 1
        // After: the read of p becomes 7 and the return folds to 8. The assignment to the parameter stays.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Constant", IrType.U32);
        IrVariableId p = function.Parameter("p", IrType.U32);
        function.Define(Block(Assign(p, U32(7)), Return(Add(Read(p), U32(1)))));
        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        IrFunction result = optimized.Resolve(function.Id);
        Assert.Equal(U32(8), new IrInterpreter(optimized).Invoke(function.Id, U32(1)));
        Assert.Equal(U32(8), ((IrReturnStatement)result.Body.Statements[^1]).Value);
        await VerifyProgramAsync(original, optimized);
    }

    [Fact]
    public async Task Optimize_ConstantBranchCondition_FoldsBranch()
    {
        // Before: x = 5; if (x == 5) return p + 1 else return p + 2
        // After: the branch folds, the store of x is dead, and only return p + 1 remains.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Fold", IrType.U32);
        IrVariableId p = function.Parameter("p", IrType.U32);
        IrVariableId x = function.Local("x", IrType.U32);
        function.Define(Block(Assign(x, U32(5)),
            IfElse(Equal(Read(x), U32(5)), Block(Return(Add(Read(p), U32(1)))), Block(Return(Add(Read(p), U32(2)))))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Assert.Equal(U32(8), new IrInterpreter(optimized).Invoke(function.Id, U32(7)));
        IrFunction result = optimized.Resolve(function.Id);
        Assert.IsType<IrReturnStatement>(Assert.Single(result.Body.Statements));
        await VerifyProgramAsync(original, optimized);
    }

    [Fact]
    public async Task Optimize_CopiedVariable_ReadsSourceVariable()
    {
        // Before: a = p; b = a + q; return b
        // After: a = p is dead and b is computed from p directly.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Copy", IrType.U32);
        IrVariableId p = function.Parameter("p", IrType.U32);
        IrVariableId q = function.Parameter("q", IrType.U32);
        IrVariableId a = function.Local("a", IrType.U32);
        IrVariableId b = function.Local("b", IrType.U32);
        function.Define(Block(Assign(a, Read(p)), Assign(b, Add(Read(a), Read(q))), Return(Read(b))));
        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Assert.Equal(U32(9), new IrInterpreter(optimized).Invoke(function.Id, U32(4), U32(5)));
        IrFunction result = optimized.Resolve(function.Id);
        Assert.Equal(2, result.Body.Statements.Count);
        await VerifyProgramAsync(original, optimized);
    }

    [Fact]
    public async Task Optimize_CopySourceReassigned_StopsPropagation()
    {
        // Before: a = p; p = 9; return a + p
        // After: a keeps the old value of p, so a must still be read.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Source", IrType.U32);
        IrVariableId p = function.Parameter("p", IrType.U32);
        IrVariableId a = function.Local("a", IrType.U32);
        function.Define(Block(Assign(a, Read(p)), Assign(p, U32(9)), Return(Add(Read(a), Read(p)))));
        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Assert.Equal(U32(13), new IrInterpreter(optimized).Invoke(function.Id, U32(4)));
        await VerifyProgramAsync(original, optimized);
    }

    [Fact]
    public async Task Optimize_RepeatedExpressionInNestedBlock_ReusesStoredValue()
    {
        // Before: a = p * q + r; if (c) return p * q + r + 1; return a
        // After: the nested block reads a instead of recomputing p * q + r.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Nested", IrType.U32);
        IrVariableId p = function.Parameter("p", IrType.U32);
        IrVariableId q = function.Parameter("q", IrType.U32);
        IrVariableId r = function.Parameter("r", IrType.U32);
        IrVariableId c = function.Parameter("c", IrType.Bool);
        IrVariableId a = function.Local("a", IrType.U32);
        function.Define(Block(Assign(a, Add(Multiply(Read(p), Read(q)), Read(r))),
            If(Read(c), Return(Add(Add(Multiply(Read(p), Read(q)), Read(r)), U32(1)))), Return(Read(a))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Assert.Equal(U32(18), new IrInterpreter(optimized).Invoke(function.Id, U32(3), U32(5), U32(2), Bool(true)));
        Assert.Equal(U32(17), new IrInterpreter(optimized).Invoke(function.Id, U32(3), U32(5), U32(2), Bool(false)));
        await VerifyProgramAsync(original, optimized);
    }

    [Fact]
    public async Task Optimize_RepeatedExpressionAcrossStatements_ReadsStoredValue()
    {
        // Before: a = p * q + r; b = p * q + r; return a + b
        // After: the second computation reads a, so the multiplication happens once.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Reuse", IrType.U32);
        IrVariableId p = function.Parameter("p", IrType.U32);
        IrVariableId q = function.Parameter("q", IrType.U32);
        IrVariableId r = function.Parameter("r", IrType.U32);
        IrVariableId a = function.Local("a", IrType.U32);
        IrVariableId b = function.Local("b", IrType.U32);
        IrExpression value = Add(Multiply(Read(p), Read(q)), Read(r));
        function.Define(Block(Assign(a, value), Assign(b, Add(Multiply(Read(p), Read(q)), Read(r))), Return(Add(Read(a), Read(b)))));
        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Assert.Equal(U32(34), new IrInterpreter(optimized).Invoke(function.Id, U32(3), U32(5), U32(2)));
        IrFunction result = optimized.Resolve(function.Id);
        Assert.Equal(2, result.Body.Statements.Count);
        await VerifyProgramAsync(original, optimized);
    }

    [Fact]
    public async Task Optimize_RepeatedExpressionWithChangedOperand_IsNotReused()
    {
        // Before: a = p * q + r; q = 1; b = p * q + r; return a + b
        // After: the second value uses the new q, so it is not replaced by a.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Operand", IrType.U32);
        IrVariableId p = function.Parameter("p", IrType.U32);
        IrVariableId q = function.Parameter("q", IrType.U32);
        IrVariableId r = function.Parameter("r", IrType.U32);
        IrVariableId a = function.Local("a", IrType.U32);
        IrVariableId b = function.Local("b", IrType.U32);
        function.Define(Block(Assign(a, Add(Multiply(Read(p), Read(q)), Read(r))), Assign(q, U32(1)),
            Assign(b, Add(Multiply(Read(p), Read(q)), Read(r))), Return(Add(Read(a), Read(b)))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Assert.Equal(U32(22), new IrInterpreter(optimized).Invoke(function.Id, U32(3), U32(5), U32(2)));
        await VerifyProgramAsync(original, optimized);
    }

    [Fact]
    public async Task Optimize_DeadStore_IsRemoved()
    {
        // Before: x = p + 1; x = p + 2; return x
        // After: the first store is overwritten before any read.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Dead", IrType.U32);
        IrVariableId p = function.Parameter("p", IrType.U32);
        IrVariableId x = function.Local("x", IrType.U32);
        function.Define(Block(Assign(x, Add(Read(p), U32(1))), Assign(x, Add(Read(p), U32(2))), Return(Read(x))));
        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Assert.Equal(U32(9), new IrInterpreter(optimized).Invoke(function.Id, U32(7)));
        Assert.Equal(2, optimized.Resolve(function.Id).Body.Statements.Count);
        Assert.Single(optimized.Resolve(function.Id).Locals);
        await VerifyProgramAsync(original, optimized);
    }

    [Fact]
    public async Task Optimize_VariableAssignedInLoop_IsNotConstant()
    {
        // Before: k = 1; sum = 0; i = 0; while (i < n) { sum = sum + k; k = 2; i = i + 1 } return sum + k
        // After: k is 1 only in the first iteration and after zero iterations, so no read of k becomes a constant.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Loop", IrType.U32);
        IrVariableId limit = function.Parameter("n", IrType.U32);
        IrVariableId k = function.Local("k", IrType.U32);
        IrVariableId sum = function.Local("sum", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        function.Define(Block(Assign(k, U32(1)), Assign(sum, U32(0)), Assign(i, U32(0)),
            While(Less(Read(i), Read(limit)), Assign(sum, Add(Read(sum), Read(k))), Assign(k, U32(2)), Assign(i, Add(Read(i), U32(1)))),
            Return(Add(Read(sum), Read(k)))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Check(0u, 1u);
        Check(1u, 3u);
        Check(3u, 7u);

        await VerifyProgramAsync(original, optimized);

        void Check(uint n, uint expected)
        {
            Assert.Equal(U32(expected), new IrInterpreter(original).Invoke(function.Id, U32(n)));
            Assert.Equal(U32(expected), new IrInterpreter(optimized).Invoke(function.Id, U32(n)));
        }
    }

    [Fact]
    public async Task Optimize_ParameterAssignments_AreKept()
    {
        // Before: p = p + 1; p = 7; return 0
        // After: parameters are never treated as dead stores or renumbered, so both assignments stay.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Parameter", IrType.U32);
        IrVariableId p = function.Parameter("p", IrType.U32);
        function.Define(Block(Assign(p, Add(Read(p), U32(1))), Assign(p, U32(7)), Return(U32(0))));
        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Assert.Equal(U32(0), new IrInterpreter(optimized).Invoke(function.Id, U32(1)));
        Assert.Equal(3, optimized.Resolve(function.Id).Body.Statements.Count);
        await VerifyProgramAsync(original, optimized);
    }

    [Theory]
    [InlineData(true, 3u)]
    [InlineData(false, 8u)]
    public async Task Optimize_ReassignmentInBranch_DropsConstant(bool c, uint expected)
    {
        // Before: x = 1; if (c) x = 2; return x + 1 when c, else x + 7
        // After: x is not constant after the branch, so the read of x stays.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Branch", IrType.U32);
        IrVariableId cond = function.Parameter("c", IrType.Bool);
        IrVariableId x = function.Local("x", IrType.U32);
        function.Define(Block(Assign(x, U32(1)), If(Read(cond), Assign(x, U32(2))), Return(Add(Read(x), U32(c ? 1u : 7u)))));
        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Assert.Equal(U32(expected), new IrInterpreter(original).Invoke(function.Id, Bool(c)));
        Assert.Equal(U32(expected), new IrInterpreter(optimized).Invoke(function.Id, Bool(c)));
        await VerifyProgramAsync(original, optimized, c ? "Taken" : "Skipped");
    }

    [Fact]
    public async Task Optimize_RemovedTemporary_RenumbersRemainingTemporaries()
    {
        // Before: x = (p * q + r) * (p * q + r); return (p ^ q + r) * (p ^ q + r)
        // After: the first temporary vanishes with x, and the second one takes the first temporary's ID. The parameters and x keep theirs.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Renumber", IrType.U32);
        IrVariableId p = function.Parameter("p", IrType.U32);
        IrVariableId q = function.Parameter("q", IrType.U32);
        IrVariableId r = function.Parameter("r", IrType.U32);
        IrVariableId x = function.Local("x", IrType.U32);
        IrExpression first = Add(Multiply(Read(p), Read(q)), Read(r));
        IrExpression second = Add(Multiply(Xor(Read(p), Read(q)), Read(r)), Read(q));
        function.Define(Block(Assign(x, Multiply(first, Add(Multiply(Read(p), Read(q)), Read(r)))),
            Return(Multiply(second, Add(Multiply(Xor(Read(p), Read(q)), Read(r)), Read(q))))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        IrFunction result = optimized.Resolve(function.Id);
        Assert.Equal(2, result.Locals.Count);
        Assert.Equal("x", result.Locals[0].Name);
        Assert.Equal("temporary1", result.Locals[1].Name);
        Assert.Equal(new IrInterpreter(original).Invoke(function.Id, U32(3), U32(5), U32(2)), new IrInterpreter(optimized).Invoke(function.Id, U32(3), U32(5), U32(2)));
        await VerifyProgramAsync(original, optimized);
    }

    [Fact]
    public async Task Optimize_StoreReadOnlyAfterLoop_IsKept()
    {
        // Before: x = 0; i = 0; while (i < n) { i = i + 1; x = i + 5 } return x
        // After: the store of x in the loop reaches the return through the loop exit, so it stays.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("AfterLoop", IrType.U32);
        IrVariableId limit = function.Parameter("n", IrType.U32);
        IrVariableId x = function.Local("x", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        function.Define(Block(Assign(x, U32(0)), Assign(i, U32(0)),
            While(Less(Read(i), Read(limit)), Assign(i, Add(Read(i), U32(1))), Assign(x, Add(Read(i), U32(5)))), Return(Read(x))));

        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Check(0u, 0u);
        Check(3u, 8u);

        await VerifyProgramAsync(original, optimized);

        void Check(uint n, uint expected)
        {
            Assert.Equal(U32(expected), new IrInterpreter(original).Invoke(function.Id, U32(n)));
            Assert.Equal(U32(expected), new IrInterpreter(optimized).Invoke(function.Id, U32(n)));
        }
    }

    [Fact]
    public async Task Optimize_StoreThatCanTrap_IsKept()
    {
        // Before: x = p << s; x = 0; return x
        // After: the shift traps for counts of 32 and above, so the first store stays even though x is overwritten.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Trap", IrType.U32);
        IrVariableId p = function.Parameter("p", IrType.U32);
        IrVariableId s = function.Parameter("s", IrType.I32);
        IrVariableId x = function.Local("x", IrType.U32);
        function.Define(Block(Assign(x, ShiftLeft(Read(p), Read(s))), Assign(x, U32(0)), Return(Read(x))));
        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Assert.Equal(2, optimized.Resolve(function.Id).Body.Statements.Count);

        Check(3);
        Check(40);

        await VerifyProgramAsync(original, optimized);

        void Check(int count)
        {
            if (count < 32)
            {
                Assert.Equal(U32(0), new IrInterpreter(original).Invoke(function.Id, U32(1), I32(count)));
                Assert.Equal(U32(0), new IrInterpreter(optimized).Invoke(function.Id, U32(1), I32(count)));
            }
            else
            {
                Assert.ThrowsAny<IrExecutionException>(() => new IrInterpreter(original).Invoke(function.Id, U32(1), I32(count)));
                Assert.ThrowsAny<IrExecutionException>(() => new IrInterpreter(optimized).Invoke(function.Id, U32(1), I32(count)));
            }
        }
    }

    [Fact]
    public async Task Optimize_StoreWithUnknownCall_IsKept()
    {
        // Before: x = next(); x = 0; return x
        // After: the call has unknown effects, so both statements stay and the call still runs once.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId next = builder.ExternalFunction("Next", new IrFunctionSignature(IrType.U32, []));
        IrFunctionBuilder function = builder.Function("Unknown", IrType.U32);
        IrVariableId x = function.Local("x", IrType.U32);
        function.Define(Block(Assign(x, Call(next)), Assign(x, U32(0)), Return(Read(x))));
        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        int calls = 0;
        Assert.Equal(U32(0), new IrInterpreter(optimized, (_, _) => U32((uint)++calls)).Invoke(function.Id));
        Assert.Equal(1, calls);
        Assert.Equal(2, optimized.Resolve(function.Id).Body.Statements.Count);
        await VerifyProgramAsync(original, optimized);
    }

    [Fact]
    public async Task Optimize_UnusedTemporary_IsRemoved()
    {
        // Before: x = (p * q + r) * (p * q + r); return p
        // After: the temporary shared by the statement and the store of x are both dead, so the function declares only x.
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Unused", IrType.U32);
        IrVariableId p = function.Parameter("p", IrType.U32);
        IrVariableId q = function.Parameter("q", IrType.U32);
        IrVariableId r = function.Parameter("r", IrType.U32);
        IrVariableId x = function.Local("x", IrType.U32);
        IrExpression value = Add(Multiply(Read(p), Read(q)), Read(r));
        function.Define(Block(Assign(x, Multiply(value, Add(Multiply(Read(p), Read(q)), Read(r)))), Return(Read(p))));
        IrProgram original = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(original);
        Assert.Equal(U32(3), new IrInterpreter(optimized).Invoke(function.Id, U32(3), U32(5), U32(2)));
        IrFunction result = optimized.Resolve(function.Id);
        Assert.Single(result.Locals);
        Assert.Equal("x", result.Locals[0].Name);
        await VerifyProgramAsync(original, optimized);
    }
}