using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrSmtInductiveVerifier;

#pragma warning disable IDISP001, IDISP003, IDISP004, IDISP015

public sealed class IrOptimizerCompositionalSmtTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FullProofComposesOptimizedNestedAndSequentialLoops(bool nested)
    {
        IrVariableId n = new IrVariableId(0, IrType.U32);
        IrVariableId m = new IrVariableId(1, IrType.U32);
        IrVariableId x = new IrVariableId(2, IrType.U32);
        IrVariableId i = new IrVariableId(3, IrType.U32);
        IrVariableId j = new IrVariableId(4, IrType.U32);
        IrVariableId sum = new IrVariableId(5, IrType.U32);
        IrExpression value = Xor(Multiply(Read(x), U32(3)), U32(7));
        IrLoopStatement inner = While(Less(Read(j), Read(m)), Assign(sum, Add(Read(sum), value)), Assign(j, Add(Read(j), U32(1))));
        IrLoopStatement first = nested
            ? While(Less(Read(i), Read(n)), Assign(j, U32(0)), inner, Assign(i, Add(Read(i), U32(1))))
            : While(Less(Read(i), Read(n)), Assign(sum, Add(Read(sum), value)), Assign(i, Add(Read(i), U32(1))));

        IrBlock body = nested
            ? Block(Assign(i, U32(0)), Assign(j, U32(0)), Assign(sum, U32(0)), first, Return(Read(sum)))
            : Block(Assign(i, U32(0)), Assign(j, U32(0)), Assign(sum, U32(0)), first, Assign(j, U32(0)), inner, Return(Read(sum)));

        IrFunction before = new IrFunction("Compose", IrType.U32,
            [new IrVariable("n", IrType.U32), new IrVariable("m", IrType.U32), new IrVariable("x", IrType.U32)],
            [new IrVariable("i", IrType.U32), new IrVariable("j", IrType.U32), new IrVariable("sum", IrType.U32)], body);

        IrFunction after = IrOptimizer.Optimize(before);
        IrLoopStatement[] a = Loops(before.Body);
        IrLoopStatement[] b = Loops(after.Body);
        Assert.Equal(2, b.Length);

        int Temp(IrLoopStatement loop)
        {
            IrAssignmentStatement add = loop.Body.Statements.OfType<IrAssignmentStatement>().Single(assignment => assignment.VariableId == sum);
            return Assert.IsType<IrVariableExpression>(Assert.IsType<IrBinaryExpression>(add.Value).Right).VariableId.Value;
        }

        int firstTemp = Temp(nested ? b[1] : b[0]);
        int secondTemp = Temp(b[1]);

        Certificate Make(int counter, int limit, int temp, bool second)
        {
            BoolExpr Invariant(Context context, IReadOnlyList<Expr> left, IReadOnlyList<Expr> right)
            {
                BitVecExpr expected = context.MkBVXOR(context.MkBVMul((BitVecExpr)right[2], context.MkBV(3, 32)), context.MkBV(7, 32));
                BoolExpr phase = context.MkTrue();
                if (second)
                    phase = nested ? context.MkBVULT((BitVecExpr)left[3], (BitVecExpr)left[0]) : context.MkEq(left[3], left[0]);

                return context.MkAnd(EqualState(context, left, right, before.VariableCount),
                    context.MkBVULE((BitVecExpr)left[counter], (BitVecExpr)left[limit]), context.MkEq(right[temp], expected), phase);
            }

            return new Certificate(Invariant, (context, left, _) => Remaining(context, left, limit, counter),
                (context, left, right) => context.MkAnd(Invariant(context, left, right), context.MkEq(left[counter], left[limit])));
        }

        Plan plan = new Plan([new LoopPair(a[0], b[0], Make(3, 0, firstTemp, false)), new LoopPair(a[1], b[1], Make(4, 1, secondTemp, true))]);
        IrSmtVerifier.AssertInductiveEquivalent(before, after, plan);
        Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded, IrSmtVerifier.CheckBoundedEquivalent(before, after, 1).Status);

        foreach ((uint outer, uint innerCount) in new[] { (0U, 0U), (0U, 3U), (2U, 0U), (2U, 3U) })
        {
            uint iterations = nested ? outer * innerCount : outer + innerCount;
            IrLiteral expected = U32(iterations * ((11U * 3U) ^ 7U));

            foreach (IrFunction function in new[] { before, after })
                Assert.Equal(expected, new IrInterpreter(new IrProgram([function])).Invoke(new IrFunctionId(0, IrType.U32), U32(outer), U32(innerCount), U32(11)));
        }
    }

    [Theory]
    [InlineData(IrFunctionEffects.None)]
    [InlineData(IrFunctionEffects.Pure)]
    [InlineData(IrFunctionEffects.Pure | IrFunctionEffects.Total)]
    public void NestedLoopSummariesPreserveControlTrapsAndExternalHistories(IrFunctionEffects effects)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId mark = builder.ExternalFunction("Mark", new IrFunctionSignature(IrType.U32, [IrType.U32, IrType.U32]));
        IrFunctionBuilder function = builder.Function("Control", IrType.U32);
        IrVariableId n = function.Parameter("n", IrType.U32);
        IrVariableId m = function.Parameter("m", IrType.U32);
        IrVariableId skip = function.Parameter("skip", IrType.Bool);
        IrVariableId stop = function.Parameter("stop", IrType.Bool);
        IrVariableId early = function.Parameter("early", IrType.Bool);
        IrVariableId divisor = function.Parameter("divisor", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId j = function.Local("j", IrType.U32);
        IrVariableId sum = function.Local("sum", IrType.U32);
        IrLoopStatement inner = While(Less(Read(j), Read(m)), Assign(j, Add(Read(j), U32(1))),
            Assign(sum, Add(Read(sum), Divide(Call(mark, Read(i), Read(j)), Read(divisor)))),
            If(AndAlso(Read(skip), Equal(Read(j), U32(1))), new IrContinueStatement()),
            If(AndAlso(Read(stop), Equal(Read(j), U32(2))), new IrBreakStatement()),
            If(AndAlso(Read(early), Equal(Read(i), U32(2))), Return(Read(sum))));

        IrLoopStatement outer = While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1))),
            If(AndAlso(Read(skip), Equal(Read(i), U32(1))), new IrContinueStatement()), Assign(j, U32(0)), inner,
            If(AndAlso(Read(stop), Equal(Read(i), U32(2))), new IrBreakStatement()), Assign(sum, Add(Read(sum), Read(i))));

        function.Define(Block(Assign(i, U32(0)), Assign(j, U32(0)), Assign(sum, U32(0)), outer, Return(Read(sum))));
        IrProgram program = builder.Build();
        IrFunction root = program.Resolve(function.Id);
        Certificate outerCertificate = Counter(root.VariableCount, n.Value, i.Value);
        Certificate innerCertificate = Counter(root.VariableCount, m.Value, j.Value);
        Plan plan = new Plan([new LoopPair(outer, outer, outerCertificate), new LoopPair(inner, inner, innerCertificate)]);
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = _ => effects };

        IrSmtVerifier.AssertInductiveEquivalent(root, root, plan, program, program, options);

        foreach ((uint count, uint width, bool skipping, bool stopping, bool returning, uint denominator) in new[]
                 {
                     (0U, 3U, false, false, false, 0U),
                     (3U, 3U, true, false, false, 1U),
                     (3U, 3U, false, true, false, 1U),
                     (3U, 3U, false, false, true, 1U),
                     (3U, 3U, false, false, false, 0U),
                     (3U, 0U, false, false, false, 1U)
                 })
        {
            IrSmtVerifier.AssertMatchesInterpreter(program, function.Id,
                [U32(count), U32(width), Bool(skipping), Bool(stopping), Bool(returning), U32(denominator)], 3,
                (_, values) => U32((((IrU32Literal)values[0]).Value * 7) + ((IrU32Literal)values[1]).Value), options);
        }
    }

    [Fact]
    public void ConditionalLoopsComposeWithLaterLoops()
    {
        IrVariableId enabled = new IrVariableId(0, IrType.Bool);
        IrVariableId n = new IrVariableId(1, IrType.U32);
        IrVariableId m = new IrVariableId(2, IrType.U32);
        IrVariableId i = new IrVariableId(3, IrType.U32);
        IrVariableId j = new IrVariableId(4, IrType.U32);
        IrVariableId sum = new IrVariableId(5, IrType.U32);
        IrFunction before = new IrFunction("Conditional", IrType.U32,
            [new IrVariable("enabled", IrType.Bool), new IrVariable("n", IrType.U32), new IrVariable("m", IrType.U32)],
            [new IrVariable("i", IrType.U32), new IrVariable("j", IrType.U32), new IrVariable("sum", IrType.U32)],
            Block(Assign(i, U32(0)), Assign(j, U32(0)), Assign(sum, U32(0)), IfElse(Read(enabled),
                    Block(While(Less(Read(i), Read(n)), Assign(sum, Add(Read(sum), U32(1))), Assign(i, Add(Read(i), U32(1))))),
                    Block(While(Less(Read(j), Read(m)), Assign(sum, Add(Read(sum), U32(2))), Assign(j, Add(Read(j), U32(1)))))),
                While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1)))), Return(Read(sum))));

        IrFunction after = IrOptimizer.Optimize(before);
        Assert.Equal(before.VariableCount, after.VariableCount);
        IrLoopStatement[] a = Loops(before.Body);
        IrLoopStatement[] b = Loops(after.Body);
        Plan plan = new Plan([new LoopPair(a[0], b[0], Counter(6, 1, 3)), new LoopPair(a[1], b[1], Counter(6, 2, 4)), new LoopPair(a[2], b[2], Counter(6, 1, 3))]);
        IrSmtVerifier.AssertInductiveEquivalent(before, after, plan);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryInnerLoopNeedsItsOwnProgressArgument(bool missingRank)
    {
        (IrFunction function, IrLoopStatement outer, IrLoopStatement inner) = NestedInfinite();
        Certificate innerCertificate = new Certificate((context, a, b) => EqualState(context, a, b, function.VariableCount),
            missingRank ? null : (context, _, _) => context.MkInt(0), (context, _, _) => context.MkFalse());

        Plan plan = new Plan([new LoopPair(outer, outer, Counter(function.VariableCount, 0, 1)), new LoopPair(inner, inner, innerCertificate)]);
        Result result = IrSmtVerifier.CheckInductiveEquivalent(function, function, plan);
        Assert.Equal(ProofStatus.Inconclusive, result.Status);
        Assert.Contains(missingRank ? "ranking function" : "strict decrease", result.Diagnostic, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExitSummariesMustBeProvedBeforeComposition(bool breakExit)
    {
        IrVariableId n = new IrVariableId(0, IrType.U32);
        IrVariableId i = new IrVariableId(1, IrType.U32);
        IrVariableId j = new IrVariableId(2, IrType.U32);
        IrLoopStatement first = breakExit
            ? While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1))), new IrBreakStatement())
            : While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1))));

        IrLoopStatement second = While(Less(Read(j), Read(n)), Assign(j, Add(Read(j), U32(1))));
        IrFunction function = new IrFunction("Summaries", IrType.U32, [new IrVariable("n", IrType.U32)],
            [new IrVariable("i", IrType.U32), new IrVariable("j", IrType.U32)], Block(Assign(i, U32(0)), Assign(j, U32(0)), first, second, Return(Read(j))));

        Certificate valid = Counter(3, 0, 1);
        Certificate invalid = valid with { Summary = (context, a, _) => context.MkEq(a[1], breakExit ? a[0] : context.MkBVAdd((BitVecExpr)a[0], context.MkBV(1, 32))) };
        Plan plan = new Plan([new LoopPair(first, first, invalid), new LoopPair(second, second, Counter(3, 0, 2))]);
        Result result = IrSmtVerifier.CheckInductiveEquivalent(function, function, plan);
        Assert.Equal(ProofStatus.Inconclusive, result.Status);
        Assert.Contains(breakExit ? "break exit summary" : "false-condition exit summary", result.Diagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void SequentialSummariesCannotHideEffectsBetweenLoops()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId mark = builder.ExternalFunction("Mark", new IrFunctionSignature(IrType.U32, []));
        IrFunctionBuilder function = builder.Function("Between", IrType.U32);
        IrVariableId n = function.Parameter("n", IrType.U32);
        IrVariableId i = function.Local("i", IrType.U32);
        IrVariableId j = function.Local("j", IrType.U32);
        IrVariableId saved = function.Local("saved", IrType.U32);
        IrLoopStatement first = While(Less(Read(i), Read(n)), Assign(saved, Call(mark)), Assign(i, Add(Read(i), U32(1))));
        IrLoopStatement second = While(Less(Read(j), Read(n)), Assign(saved, Call(mark)), Assign(j, Add(Read(j), U32(1))));
        function.Define(Block(Assign(i, U32(0)), Assign(j, U32(0)), Assign(saved, U32(0)), first, Assign(saved, Call(mark)), second, Return(Read(saved))));
        IrProgram before = builder.Build();
        IrFunction old = before.Resolve(function.Id);
        IrFunction changed = new IrFunction(old.Name, old.ReturnType, old.Parameters, old.Locals,
            Block(Assign(i, U32(0)), Assign(j, U32(0)), Assign(saved, U32(0)), first, second, Return(Read(saved))));

        IrCallable[] callables = before.Callables.ToArray();
        callables[function.Id.Value] = changed;
        IrProgram after = new IrProgram(callables);
        Plan plan = new Plan([new LoopPair(first, first, Counter(4, 0, 1)), new LoopPair(second, second, Counter(4, 0, 2))]);
        Result result = IrSmtVerifier.CheckInductiveEquivalent(old, changed, plan, before, after);
        Assert.Equal(ProofStatus.Inconclusive, result.Status);
        Assert.Contains("loop entry outcomes and effects", result.Diagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void InnerReturnValuesMustAgreeBeforeTheOuterLoopCanUseASummary()
    {
        IrVariableId n = new IrVariableId(0, IrType.U32);
        IrVariableId m = new IrVariableId(1, IrType.U32);
        IrVariableId i = new IrVariableId(2, IrType.U32);
        IrVariableId j = new IrVariableId(3, IrType.U32);
        IrLoopStatement innerA = While(Less(Read(j), Read(m)), Return(Read(i)));
        IrLoopStatement innerB = While(Less(Read(j), Read(m)), Return(Add(Read(i), U32(1))));
        IrLoopStatement outerA = While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1))), Assign(j, U32(0)), innerA);
        IrLoopStatement outerB = While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1))), Assign(j, U32(0)), innerB);
        IrVariable[] parameters = [new IrVariable("n", IrType.U32), new IrVariable("m", IrType.U32)];
        IrVariable[] locals = [new IrVariable("i", IrType.U32), new IrVariable("j", IrType.U32)];
        IrFunction before = new IrFunction("Returns", IrType.U32, parameters, locals,
            Block(Assign(i, U32(0)), Assign(j, U32(0)), outerA, Return(Read(i))));

        IrFunction after = new IrFunction("ChangedReturn", IrType.U32, parameters, locals,
            Block(Assign(i, U32(0)), Assign(j, U32(0)), outerB, Return(Read(i))));

        Plan plan = new Plan([new LoopPair(outerA, outerB, Counter(4, 0, 2)), new LoopPair(innerA, innerB, Counter(4, 1, 3))]);
        Result result = IrSmtVerifier.CheckInductiveEquivalent(before, after, plan);
        Assert.Equal(ProofStatus.Inconclusive, result.Status);
        Assert.Contains("body completion", result.Diagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void NestedConditionTrapsCannotBecomeNormalExits()
    {
        IrVariableId n = new IrVariableId(0, IrType.U32);
        IrVariableId i = new IrVariableId(1, IrType.U32);
        IrVariableId j = new IrVariableId(2, IrType.U32);
        IrLoopStatement inner = While(Less(Divide(U32(12), Subtract(U32(3), Read(j))), U32(100)), Assign(j, Add(Read(j), U32(1))));
        IrLoopStatement outer = While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1))), Assign(j, U32(0)), inner);
        IrFunction function = new IrFunction("NestedTrap", IrType.U32, [new IrVariable("n", IrType.U32)],
            [new IrVariable("i", IrType.U32), new IrVariable("j", IrType.U32)], Block(Assign(i, U32(0)), Assign(j, U32(0)), outer, Return(Read(i))));

        Certificate innerCertificate = new Certificate((context, a, b) => context.MkAnd(EqualState(context, a, b, 3),
                context.MkBVULE((BitVecExpr)a[2], context.MkBV(3, 32))),
            (context, a, _) => context.MkBVSub(context.MkBV(3, 32), (BitVecExpr)a[2]), (context, _, _) => context.MkFalse());

        Plan plan = new Plan([new LoopPair(outer, outer, Counter(3, 0, 1)), new LoopPair(inner, inner, innerCertificate)]);
        IrSmtVerifier.AssertInductiveEquivalent(function, function, plan);
        IrProgram program = new IrProgram([function]);
        IrSmtVerifier.AssertMatchesInterpreter(program, new IrFunctionId(0, IrType.U32), [U32(0)], 3);
        IrSmtVerifier.AssertMatchesInterpreter(program, new IrFunctionId(0, IrType.U32), [U32(1)], 3);
    }

    private static (IrFunction Function, IrLoopStatement Outer, IrLoopStatement Inner) NestedInfinite()
    {
        IrVariableId n = new IrVariableId(0, IrType.U32);
        IrVariableId i = new IrVariableId(1, IrType.U32);
        IrLoopStatement inner = While(Bool(true), new IrContinueStatement());
        IrLoopStatement outer = While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1))), inner);
        IrFunction function = new IrFunction("InfiniteInner", IrType.U32, [new IrVariable("n", IrType.U32)], [new IrVariable("i", IrType.U32)],
            Block(Assign(i, U32(0)), outer, Return(Read(i))));

        return (function, outer, inner);
    }

    private static Certificate Counter(int count, int limit, int index) => new Certificate((context, a, b) => context.MkAnd(EqualState(context, a, b, count), context.MkBVULE((BitVecExpr)a[index], (BitVecExpr)a[limit])),
        (context, a, _) => Remaining(context, a, limit, index));

    private static BitVecExpr Remaining(Context context, IReadOnlyList<Expr> a, int limit, int index) => context.MkBVSub((BitVecExpr)a[limit], (BitVecExpr)a[index]);

    private static BoolExpr EqualState(Context context, IReadOnlyList<Expr> a, IReadOnlyList<Expr> b, int count) => context.MkAnd(Enumerable.Range(0, count).Select(index => context.MkEq(a[index], b[index])).ToArray());

    private static IrLoopStatement[] Loops(IrBlock block)
    {
        List<IrLoopStatement> result = new List<IrLoopStatement>();

        void Visit(IrBlock current)
        {
            foreach (IrStatement statement in current.Statements)
            {
                if (statement is IrLoopStatement loop)
                {
                    result.Add(loop);
                    Visit(loop.Body);
                }
                else if (statement is IrIfStatement branch)
                {
                    Visit(branch.IfTrue);
                    if (branch.IfFalse != null)
                        Visit(branch.IfFalse);
                }
            }
        }

        Visit(block);
        return result.ToArray();
    }
}