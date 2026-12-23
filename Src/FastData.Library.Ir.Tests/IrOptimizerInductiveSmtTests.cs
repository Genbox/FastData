using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

public sealed class IrOptimizerInductiveSmtTests
{
    [Fact]
    public void CheckInductiveEquivalent_WrappingUnsignedRank_IsInconclusive()
    {
        IrVariableId i = new IrVariableId(0, IrType.U8);
        IrFunction function = new IrFunction("Wrapping", IrType.U8, [new IrVariable("i", IrType.U8)], [],
            Block(While(Bool(true), Assign(i, Add(Read(i), new IrU8Literal(1)))), Return(new IrU8Literal(0))));

        IrSmtCompositionalVerifier.Certificate certificate = new IrSmtCompositionalVerifier.Certificate(EqualState,
            (context, a, _) => context.MkBVSub(context.MkBV(255, 8), (BitVecExpr)a[0]));

        IrSmtCompositionalVerifier.Result result = IrSmtVerifier.CheckInductiveEquivalent(function, function, SingleLoopPlan(function, function, certificate));
        Assert.Equal(IrSmtCompositionalVerifier.ProofStatus.Inconclusive, result.Status);
        Assert.Contains("strict decrease", result.Diagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void Optimize_ConditionTrapInLoop_ProvesFullEquivalence()
    {
        IrVariableId i = new IrVariableId(0, IrType.U32);
        IrFunction before = new IrFunction("ConditionTrap", IrType.U32, [], [new IrVariable("i", IrType.U32)],
            Block(Assign(i, U32(0)), While(Less(Divide(U32(12), Subtract(U32(3), Read(i))), U32(100)),
                Assign(i, Add(Read(i), U32(1))), new IrContinueStatement()), Return(Read(i))));

        IrSmtCompositionalVerifier.Certificate certificate = new IrSmtCompositionalVerifier.Certificate((context, a, b) => context.MkAnd(EqualState(context, a, b), context.MkBVULE((BitVecExpr)a[0], context.MkBV(3, 32))),
            (context, a, _) => context.MkBV2Int(context.MkBVSub(context.MkBV(3, 32), (BitVecExpr)a[0]), false));

        IrFunction after = IrOptimizer.Optimize(before);
        IrSmtVerifier.AssertInductiveEquivalent(before, after, SingleLoopPlan(before, after, certificate));
        Assert.Throws<DivideByZeroException>(() => new IrInterpreter(new IrProgram([before])).Invoke(new IrFunctionId(0, IrType.U32)));
    }

    [Fact]
    public void CheckInductiveEquivalent_DifferentExitValues_IsInconclusive()
    {
        IrFunction before = Count();
        IrFunction after = new IrFunction("ChangedExit", before.ReturnType, before.Parameters, before.Locals,
            new IrBlock([.. before.Body.Statements.Take(2), Return(Add(Read(new IrVariableId(1, IrType.U32)), U32(1)))]));

        IrSmtCompositionalVerifier.Result result = IrSmtVerifier.CheckInductiveEquivalent(before, after, SingleLoopPlan(before, after, CountingCertificate(0, 1)));
        Assert.Equal(IrSmtCompositionalVerifier.ProofStatus.Inconclusive, result.Status);
        Assert.Contains("function exit", result.Diagnostic, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(IrFunctionEffects.None)]
    [InlineData(IrFunctionEffects.Pure)]
    [InlineData(IrFunctionEffects.Pure | IrFunctionEffects.Total)]
    public void Optimize_LoopWithEffectsTrapsAndControlFlow_ProvesFullEquivalence(IrFunctionEffects effects)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId tick = builder.ExternalFunction("Tick", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionBuilder function = builder.Function("Control", IrType.U32);
        IrVariableId n = function.Parameter("n", IrType.U32);
        IrVariableId divisor = function.Parameter("divisor", IrType.U32);
        IrVariableId skip = function.Parameter("skip", IrType.Bool);
        IrVariableId stop = function.Parameter("stop", IrType.Bool);
        IrVariableId early = function.Parameter("early", IrType.Bool);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId sum = function.Local("sum", IrType.U32);
        function.Define(Block(Assign(i, U32(0)), Assign(sum, U32(0)), While(Less(Read(i), Read(n)),
            Assign(sum, Add(Read(sum), Divide(Call(tick, Read(i)), Read(divisor)))), Assign(i, Add(Read(i), U32(1))),
            If(Read(skip), new IrContinueStatement()), If(Read(stop), new IrBreakStatement()), If(Read(early), Return(Read(sum)))), Return(Read(sum))));

        IrProgram before = builder.Build();
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = _ => effects };

        IrProgram after = IrOptimizer.Optimize(before, options);
        Assert.Equal(before.Resolve(function.Id).VariableCount, after.Resolve(function.Id).VariableCount);
        IrSmtCompositionalVerifier.Certificate certificate = CountingCertificate(n.Value, i.Value);
        IrSmtVerifier.AssertInductiveEquivalent(before.Resolve(function.Id), after.Resolve(function.Id), SingleLoopPlan(before.Resolve(function.Id), after.Resolve(function.Id), certificate), before, after, options);

        foreach (IrProgram program in new[] { before, after })
        {
            foreach ((uint count, uint denominator, bool skipping, bool stopping, bool returning) in new[]
                     {
                         (0U, 0U, false, false, false),
                         (5U, 0U, false, false, false),
                         (5U, 1U, true, false, false),
                         (5U, 1U, false, true, false),
                         (5U, 1U, false, false, true)
                     })
            {
                IrSmtVerifier.AssertMatchesInterpreter(program, function.Id,
                    [U32(count), U32(denominator), Bool(skipping), Bool(stopping), Bool(returning)], 5,
                    (_, arguments) => U32(((IrU32Literal)arguments[0]).Value + 11), options);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CheckInductiveEquivalent_ErasedOrReorderedEffectfulCalls_IsInconclusive(bool reorder)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId first = builder.ExternalFunction("First", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionId second = builder.ExternalFunction("Second", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionBuilder function = builder.Function("Effects", IrType.U32);
        IrVariableId n = function.Parameter("n", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId saved = function.Local("saved", IrType.U32);
        IrStatement a = Assign(saved, Call(first, Read(i)));
        IrStatement b = Assign(saved, Call(second, Read(i)));
        IrStatement increment = Assign(i, Add(Read(i), U32(1)));
        function.Define(Block(Assign(i, U32(0)), Assign(saved, U32(0)), While(Less(Read(i), Read(n)), a, b, increment), Return(Read(saved))));
        IrProgram before = builder.Build();
        IrFunction old = before.Resolve(function.Id);
        IrLoopStatement changedLoop = new IrLoopStatement(Less(Read(i), Read(n)), reorder ? Block(b, a, increment) : Block(b, increment));
        IrFunction changed = new IrFunction(old.Name, old.ReturnType, old.Parameters, old.Locals,
            Block(Assign(i, U32(0)), Assign(saved, U32(0)), changedLoop, Return(Read(saved))));

        IrCallable[] callables = before.Callables.ToArray();
        callables[function.Id.Value] = changed;
        IrProgram after = new IrProgram(callables);
        IrSmtCompositionalVerifier.Result result = IrSmtVerifier.CheckInductiveEquivalent(old, changed, SingleLoopPlan(old, changed, CountingCertificate(n.Value, i.Value)), before, after);
        Assert.Equal(IrSmtCompositionalVerifier.ProofStatus.Inconclusive, result.Status);
        Assert.Contains("body completion", result.Diagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void Optimize_InvariantCodeMotion_ProvesEquivalenceForAllIterationCounts()
    {
        IrVariableId x = new IrVariableId(0, IrType.U32);
        IrVariableId n = new IrVariableId(1, IrType.U32);
        IrVariableId i = new IrVariableId(2, IrType.U32);
        IrVariableId sum = new IrVariableId(3, IrType.U32);
        IrExpression value = Xor(Multiply(Read(x), U32(3)), U32(7));
        IrFunction before = new IrFunction("Hoist", IrType.U32, [new IrVariable("x", IrType.U32), new IrVariable("n", IrType.U32)],
            [new IrVariable("i", IrType.U32), new IrVariable("sum", IrType.U32)],
            Block(Assign(i, U32(0)), Assign(sum, U32(0)), While(Less(Read(i), Read(n)),
                Assign(sum, Add(Read(sum), value)), Assign(i, Add(Read(i), U32(1)))), Return(Read(sum))));

        IrFunction after = IrOptimizer.Optimize(before);
        Assert.Equal(before.VariableCount + 1, after.VariableCount);
        IrSmtCompositionalVerifier.Certificate certificate = new IrSmtCompositionalVerifier.Certificate((context, a, b) =>
        {
            BitVecExpr expected = context.MkBVXOR(context.MkBVMul((BitVecExpr)b[0], context.MkBV(3, 32)), context.MkBV(7, 32));
            return context.MkAnd(EqualState(context, a, b), context.MkBVULE((BitVecExpr)a[2], (BitVecExpr)a[1]), context.MkEq(b[4], expected));
        }, (context, a, _) => Remaining(context, a, 1, 2));

        IrSmtCompositionalVerifier.Result result = IrSmtVerifier.CheckInductiveEquivalent(before, after, SingleLoopPlan(before, after, certificate));
        Assert.Equal(IrSmtCompositionalVerifier.ProofStatus.ProvenEquivalent, result.Status);
        Assert.Equal(10, result.ObligationsProved);
        Assert.Contains("Full unbounded", result.Diagnostic, StringComparison.Ordinal);
        Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded, IrSmtVerifier.CheckBoundedEquivalent(before, after, 1).Status);
        IrFunction twice = IrOptimizer.Optimize(after);
        IrSmtVerifier.AssertInductiveEquivalent(before, twice, SingleLoopPlan(before, twice, certificate));

        foreach (uint count in new[] { 0U, 1U, 7U })
        {
            IrLiteral expected = U32(unchecked(count * ((11U * 3U) ^ 7U)));
            Assert.Equal(expected, new IrInterpreter(new IrProgram([before])).Invoke(new IrFunctionId(0, IrType.U32), U32(11), U32(count)));
            Assert.Equal(expected, new IrInterpreter(new IrProgram([after])).Invoke(new IrFunctionId(0, IrType.U32), U32(11), U32(count)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CheckInductiveEquivalent_InvalidInvariant_ReportsInitiationOrPreservation(bool initiated)
    {
        IrFunction function = Count();
        IrSmtCompositionalVerifier.Certificate certificate = new IrSmtCompositionalVerifier.Certificate((context, a, b) =>
                context.MkAnd(EqualState(context, a, b), context.MkEq(a[1], context.MkBV(initiated ? 0U : 1U, 32))),
            (context, _, _) => context.MkInt(0));

        IrSmtCompositionalVerifier.Result result = IrSmtVerifier.CheckInductiveEquivalent(function, function, SingleLoopPlan(function, function, certificate));
        Assert.Equal(IrSmtCompositionalVerifier.ProofStatus.Inconclusive, result.Status);
        Assert.Contains(initiated ? "invariant preservation" : "invariant initiation", result.Diagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void AssertInductiveEquivalent_NestedLoops_ProvesWithOneCertificatePerLoop()
    {
        IrVariableId i = new IrVariableId(0, IrType.U32);
        IrVariableId j = new IrVariableId(1, IrType.U32);
        IrFunction function = new IrFunction("Nested", IrType.U32, [], [new IrVariable("i", IrType.U32), new IrVariable("j", IrType.U32)],
            Block(Assign(i, U32(0)), Assign(j, U32(0)), While(Less(Read(i), U32(2)), Assign(j, U32(0)),
                While(Less(Read(j), U32(2)), Assign(j, Add(Read(j), U32(1)))), Assign(i, Add(Read(i), U32(1)))), Return(Read(i))));

        IrLoopStatement outer = function.Body.Statements.OfType<IrLoopStatement>().Single();
        IrLoopStatement inner = outer.Body.Statements.OfType<IrLoopStatement>().Single();

        static IrSmtCompositionalVerifier.Certificate Counter(int index) => new IrSmtCompositionalVerifier.Certificate((context, a, b) =>
                context.MkAnd(EqualState(context, a, b), context.MkBVULE((BitVecExpr)a[index], context.MkBV(2, 32))),
            (context, a, _) => context.MkBVSub(context.MkBV(2, 32), (BitVecExpr)a[index]));

        IrSmtCompositionalVerifier.Plan plan = new IrSmtCompositionalVerifier.Plan([new IrSmtCompositionalVerifier.LoopPair(outer, outer, Counter(0)), new IrSmtCompositionalVerifier.LoopPair(inner, inner, Counter(1))]);
        IrSmtVerifier.AssertInductiveEquivalent(function, function, plan);
        Assert.Equal(IrSmtVerifier.BoundedStatus.EquivalentWithinBound, IrSmtVerifier.CheckBoundedEquivalent(function, function, 2).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CheckInductiveEquivalent_InfiniteLoopWithoutProgress_IsInconclusive(bool supplyConstantRank)
    {
        IrFunction function = new IrFunction("Infinite", IrType.U32, [], [], Block(While(Bool(true), new IrContinueStatement()), Return(U32(0))));
        IrSmtCompositionalVerifier.Certificate certificate = new IrSmtCompositionalVerifier.Certificate((context, _, _) => context.MkTrue(),
            supplyConstantRank ? (context, _, _) => context.MkInt(0) : null);

        IrSmtCompositionalVerifier.Result result = IrSmtVerifier.CheckInductiveEquivalent(function, function, SingleLoopPlan(function, function, certificate));
        Assert.Equal(IrSmtCompositionalVerifier.ProofStatus.Inconclusive, result.Status);
        Assert.Contains(supplyConstantRank ? "strict decrease" : "ranking function", result.Diagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void CheckInductiveEquivalent_TrapMovedBeforeLoopEffect_IsInconclusive()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId mark = builder.ExternalFunction("Mark", new IrFunctionSignature(IrType.U32, []));
        IrFunctionBuilder function = builder.Function("TrapOrder", IrType.U32);
        IrVariableId n = function.Parameter("n", IrType.U32);
        IrVariableId divisor = function.Parameter("divisor", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId saved = function.Local("saved", IrType.U32);
        IrStatement effect = Assign(saved, Call(mark));
        IrStatement failure = Assign(saved, Divide(U32(1), Read(divisor)));
        IrStatement increment = Assign(i, Add(Read(i), U32(1)));
        function.Define(Block(Assign(i, U32(0)), Assign(saved, U32(0)),
            While(Less(Read(i), Read(n)), effect, failure, increment), Return(Read(saved))));

        IrProgram before = builder.Build();
        IrFunction old = before.Resolve(function.Id);
        IrFunction changed = new IrFunction(old.Name, old.ReturnType, old.Parameters, old.Locals,
            Block(Assign(i, U32(0)), Assign(saved, U32(0)), While(Less(Read(i), Read(n)), failure, effect, increment), Return(Read(saved))));

        IrCallable[] callables = before.Callables.ToArray();
        callables[function.Id.Value] = changed;
        IrProgram after = new IrProgram(callables);
        IrSmtCompositionalVerifier.Result result = IrSmtVerifier.CheckInductiveEquivalent(old, changed, SingleLoopPlan(old, changed, CountingCertificate(n.Value, i.Value)), before, after);
        Assert.Equal(IrSmtCompositionalVerifier.ProofStatus.Inconclusive, result.Status);
        Assert.Contains("body completion", result.Diagnostic, StringComparison.Ordinal);
    }

    private static IrSmtCompositionalVerifier.Plan SingleLoopPlan(IrFunction before, IrFunction after, IrSmtCompositionalVerifier.Certificate certificate) => new IrSmtCompositionalVerifier.Plan([new IrSmtCompositionalVerifier.LoopPair(before.Body.Statements.OfType<IrLoopStatement>().Single(), after.Body.Statements.OfType<IrLoopStatement>().Single(), certificate, before, after)]);

    private static IrFunction Count()
    {
        IrVariableId n = new IrVariableId(0, IrType.U32);
        IrVariableId i = new IrVariableId(1, IrType.U32);
        return new IrFunction("Count", IrType.U32, [new IrVariable("n", IrType.U32)], [new IrVariable("i", IrType.U32)],
            Block(Assign(i, U32(0)), While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1)))), Return(Read(i))));
    }

    private static IrSmtCompositionalVerifier.Certificate CountingCertificate(int limit, int counter) => new IrSmtCompositionalVerifier.Certificate((context, a, b) =>
            context.MkAnd(EqualState(context, a, b), context.MkBVULE((BitVecExpr)a[counter], (BitVecExpr)a[limit])),
        (context, a, _) => Remaining(context, a, limit, counter));

    private static BitVecExpr Remaining(Context context, IReadOnlyList<Expr> variables, int limit, int counter) => context.MkBVSub((BitVecExpr)variables[limit], (BitVecExpr)variables[counter]);

    private static BoolExpr EqualState(Context context, IReadOnlyList<Expr> a, IReadOnlyList<Expr> b) => context.MkAnd(Enumerable.Range(0, a.Count).Select(index => context.MkEq(a[index], b[index])).ToArray());
}