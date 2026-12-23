using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrSmtCompositionalVerifier;

public sealed class IrOptimizerCalleeSmtTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void CheckInductiveEquivalent_AcyclicWrappers_ProvesOptimizedCalleeLoops(bool nested, bool sequential)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder leaf = builder.Function("Compute", IrType.U32);
        IrVariableId n = leaf.Parameter("n", IrType.U32);
        IrVariableId m = leaf.Parameter("m", IrType.U32);
        IrVariableId x = leaf.Parameter("x", IrType.U32);
        IrVariableId i = leaf.Local("i", IrType.U32);
        IrVariableId j = leaf.Local("j", IrType.U32);
        IrVariableId sum = leaf.Local("sum", IrType.U32);
        IrExpression value = Xor(Multiply(Read(x), U32(3)), U32(7));
        IrLoopStatement inner = While(Less(Read(j), Read(m)), Assign(sum, Add(Read(sum), value)), Assign(j, Add(Read(j), U32(1))));
        IrLoopStatement outer = nested
            ? While(Less(Read(i), Read(n)), Assign(j, U32(0)), inner, Assign(i, Add(Read(i), U32(1))))
            : While(Less(Read(i), Read(n)), Assign(sum, Add(Read(sum), value)), Assign(i, Add(Read(i), U32(1))));

        IrBlock body = sequential
            ? Block(Assign(i, U32(0)), Assign(j, U32(0)), Assign(sum, U32(0)), outer, Assign(j, U32(0)), inner, Return(Read(sum)))
            : Block(Assign(i, U32(0)), Assign(j, U32(0)), Assign(sum, U32(0)), outer, Return(Read(sum)));

        leaf.Define(body);
        IrFunctionBuilder wrapper = builder.Function("Wrapper", IrType.U32);
        IrVariableId a = wrapper.Parameter("n", IrType.U32);
        IrVariableId b = wrapper.Parameter("m", IrType.U32);
        IrVariableId c = wrapper.Parameter("x", IrType.U32);
        wrapper.Define(Block(Return(Call(leaf.Id, Read(a), Read(b), Read(c)))));
        IrFunctionBuilder root = builder.Function("Root", IrType.U32);
        IrVariableId count = root.Parameter("count", IrType.U32);
        IrVariableId width = root.Parameter("width", IrType.U32);
        IrVariableId input = root.Parameter("input", IrType.U32);
        root.Define(Block(Return(Add(Call(wrapper.Id, Read(count), Read(width), Read(input)), U32(1)))));
        IrProgram before = builder.Build();
        IrProgram after = IrOptimizer.Optimize(before);
        IrLoopStatement targetOuter = after.Resolve(leaf.Id).Body.Statements.OfType<IrLoopStatement>().First();
        IrLoopStatement targetValueLoop = nested ? targetOuter.Body.Statements.OfType<IrLoopStatement>().Single() : targetOuter;

        int Temp(IrLoopStatement loop)
        {
            IrAssignmentStatement add = loop.Body.Statements.OfType<IrAssignmentStatement>().Single(assignment => assignment.VariableId == sum);
            return Assert.IsType<IrVariableExpression>(Assert.IsType<IrBinaryExpression>(add.Value).Right).VariableId.Value;
        }

        static Certificate Make(int counter, int limit, int temp) => new Certificate((context, left, right) => context.MkAnd(EqualState(context, left, right, 6),
                context.MkBVULE((BitVecExpr)left[counter], (BitVecExpr)left[limit]),
                context.MkEq(right[temp], context.MkBVXOR(context.MkBVMul((BitVecExpr)right[2], context.MkBV(3, 32)), context.MkBV(7, 32)))),
            (context, left, _) => Remaining(context, left, limit, counter));

        List<LoopPair> loops = [new LoopPair(outer, targetOuter, Make(3, 0, Temp(targetValueLoop)))];

        if (nested || sequential)
        {
            IrLoopStatement targetInner = nested ? targetValueLoop : after.Resolve(leaf.Id).Body.Statements.OfType<IrLoopStatement>().Last();
            loops.Add(new LoopPair(inner, targetInner, Make(4, 1, Temp(targetInner))));
        }

        Result proof = IrSmtVerifier.CheckInductiveEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), new Plan(loops), before, after);
        Assert.Equal(ProofStatus.ProvenEquivalent, proof.Status);
        Assert.Contains("1 certified defined callees", proof.Diagnostic, StringComparison.Ordinal);
        Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded,
            IrSmtVerifier.CheckBoundedEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), 1, before, after).Status);

        foreach (uint iterations in new[] { 0U, 1U, 3U })
        {
            uint times = nested ? iterations * 2 : iterations;
            if (sequential)
                times += 2;

            IrLiteral expected = U32((times * ((11U * 3U) ^ 7U)) + 1);

            foreach (IrProgram program in new[] { before, after })
                Assert.Equal(expected, new IrInterpreter(program).Invoke(root.Id, U32(iterations), U32(2), U32(11)));
        }
    }

    [Fact]
    public void AssertInductiveEquivalent_ArgumentTrap_SuppressesLaterArgumentsAndInfiniteCallee()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId mark = builder.ExternalFunction("Mark", new IrFunctionSignature(IrType.U32, []));
        IrFunctionBuilder infinite = builder.Function("Infinite", IrType.U32);
        infinite.Parameter("first", IrType.U32);
        infinite.Parameter("second", IrType.U32);
        infinite.Define(Block(While(Bool(true), new IrContinueStatement()), Return(U32(0))));
        IrFunctionBuilder root = builder.Function("Root", IrType.U32);
        IrExpression trap = Divide(U32(1), U32(0));
        root.Define(Block(Return(Call(infinite.Id, trap, Call(mark)))));
        IrProgram before = builder.Build();
        IrProgram after = WithBody(before, root.Id, Block(Return(trap)));
        IrSmtVerifier.AssertInductiveEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), new Plan([]), before, after);
        int effects = 0;
        Assert.Throws<DivideByZeroException>(() => new IrInterpreter(before, (_, _) =>
        {
            effects++;
            return U32(0);
        }).Invoke(root.Id));

        Assert.Equal(0, effects);
    }

    [Fact]
    public void CheckInductiveEquivalent_CalledLoopWithoutCertificate_IsInconclusive()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder callee = builder.Function("Count", IrType.U32);
        IrVariableId n = callee.Parameter("n", IrType.U32);
        IrVariableId i = callee.Local("i", IrType.U32);
        callee.Define(Block(Assign(i, U32(0)), While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1)))), Return(Read(i))));
        IrFunctionBuilder root = builder.Function("Root", IrType.U32);
        IrVariableId count = root.Parameter("count", IrType.U32);
        root.Define(Block(Return(Call(callee.Id, Read(count)))));
        IrProgram program = builder.Build();
        Result result = IrSmtVerifier.CheckInductiveEquivalent(program.Resolve(root.Id), program.Resolve(root.Id), new Plan([]), program, program);
        Assert.Equal(ProofStatus.Inconclusive, result.Status);
        Assert.Contains("Defined callee", result.Diagnostic, StringComparison.Ordinal);
        Assert.Contains("no certificate", result.Diagnostic, StringComparison.Ordinal);
        Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded,
            IrSmtVerifier.CheckBoundedEquivalent(program.Resolve(root.Id), program.Resolve(root.Id), 1, program, program).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CheckInductiveEquivalent_ChangedCalleeBody_IsInconclusive(bool changeReturn)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId mark = builder.ExternalFunction("Mark", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionBuilder callee = builder.Function("Transform", IrType.U32);
        IrVariableId n = callee.Parameter("n", IrType.U32);
        IrVariableId divisor = callee.Parameter("divisor", IrType.U32);
        IrVariableId i = callee.Local("i", IrType.U32);
        IrVariableId saved = callee.Local("saved", IrType.U32);
        IrStatement effect = Assign(saved, Call(mark, Read(i)));
        IrStatement failure = Assign(saved, Divide(U32(1), Read(divisor)));
        IrStatement step = Assign(i, Add(Read(i), U32(1)));
        IrLoopStatement loop = While(Less(Read(i), Read(n)), effect, failure, step);
        callee.Define(Block(Assign(i, U32(0)), Assign(saved, U32(0)), loop, Return(Read(saved))));
        IrFunctionBuilder root = builder.Function("Root", IrType.U32);
        IrVariableId count = root.Parameter("count", IrType.U32);
        IrVariableId denominator = root.Parameter("denominator", IrType.U32);
        root.Define(Block(Return(Call(callee.Id, Read(count), Read(denominator)))));
        IrProgram before = builder.Build();
        IrLoopStatement changedLoop = changeReturn ? loop : While(Less(Read(i), Read(n)), failure, effect, step);
        IrProgram after = WithBody(before, callee.Id, Block(Assign(i, U32(0)), Assign(saved, U32(0)), changedLoop,
            Return(changeReturn ? Add(Read(saved), U32(1)) : Read(saved))));

        Plan same = new Plan([new LoopPair(loop, loop, Counter(4, 0, 2))]);
        IrSmtVerifier.AssertInductiveEquivalent(before.Resolve(root.Id), before.Resolve(root.Id), same, before, before);
        Plan changed = new Plan([new LoopPair(loop, changedLoop, Counter(4, 0, 2))]);
        Result proof = IrSmtVerifier.CheckInductiveEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), changed, before, after);
        Assert.Equal(ProofStatus.Inconclusive, proof.Status);
        Assert.Contains("summary was not assumed", proof.Diagnostic, StringComparison.Ordinal);
        Assert.Contains(changeReturn ? "function exit" : "body completion", proof.Diagnostic, StringComparison.Ordinal);

        foreach ((uint iterations, uint d) in new[] { (0U, 0U), (1U, 0U), (3U, 1U) })
        {
            uint effects = 0;
            IrSmtVerifier.AssertMatchesInterpreter(before, root.Id, [U32(iterations), U32(d)], 3, (_, _) => U32(++effects));
        }
    }

    [Fact]
    public void Optimize_CalleeFloatReturns_PreservesSignedZeroAndNaNPayloadBits()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder callee = builder.Function("Bits", IrType.F64);
        IrVariableId n = callee.Parameter("n", IrType.U32);
        IrVariableId value = callee.Parameter("value", IrType.F64);
        IrVariableId i = callee.Local("i", IrType.U32);
        IrLoopStatement loop = While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1))));
        callee.Define(Block(Assign(i, U32(0)), loop, Return(Read(value))));
        IrFunctionBuilder root = builder.Function("Root", IrType.U64);
        IrVariableId count = root.Parameter("count", IrType.U32);
        IrVariableId bits = root.Parameter("bits", IrType.U64);
        IrExpression input = new IrConversionExpression(IrType.F64, ConversionKind.BitCast, Read(bits));
        root.Define(Block(Return(new IrConversionExpression(IrType.U64, ConversionKind.BitCast, Call(callee.Id, Read(count), input)))));
        IrProgram before = builder.Build();
        IrProgram after = IrOptimizer.Optimize(before);
        IrLoopStatement target = after.Resolve(callee.Id).Body.Statements.OfType<IrLoopStatement>().Single();
        Plan plan = new Plan([new LoopPair(loop, target, Counter(3, 0, 2))],
            [new CallCertificate(callee.Id, (context, arguments, result) => context.MkEq(result, arguments[1]))]);

        IrSmtVerifier.AssertInductiveEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), plan, before, after);

        foreach (ulong pattern in new[] { 0UL, 0x8000000000000000UL, 0x7FF0123456789ABCUL, 0xFFF8123456789ABCUL })
            Assert.Equal(new IrU64Literal(pattern), new IrInterpreter(after).Invoke(root.Id, U32(3), new IrU64Literal(pattern)));
    }

    [Fact]
    public void CheckInductiveEquivalent_CallerRankUsingCallee_RequiresProvedReturnPredicate()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder callee = builder.Function("CountDown", IrType.U32);
        IrVariableId remaining = callee.Parameter("remaining", IrType.U32);
        IrVariableId result = callee.Local("result", IrType.U32);
        IrVariableId saved = callee.Local("saved", IrType.U32);
        IrLoopStatement countdown = While(Greater(Read(remaining), U32(0)), Assign(remaining, Subtract(Read(remaining), U32(1))), Assign(result, Add(Read(result), U32(1))));
        callee.Define(Block(Assign(saved, Read(remaining)), Assign(result, U32(0)), countdown, Return(Read(result))));
        IrFunctionBuilder root = builder.Function("Caller", IrType.U32);
        IrVariableId n = root.Parameter("n", IrType.U32);
        IrVariableId i = root.Local("i", IrType.U32);
        IrVariableId sum = root.Local("sum", IrType.U32);
        IrLoopStatement outer = While(Less(Read(i), Read(n)), Assign(sum, Add(Read(sum), Call(callee.Id, U32(1)))), Assign(i, Add(Read(i), U32(1))));
        root.Define(Block(Assign(i, U32(0)), Assign(sum, U32(0)), outer, Return(Read(sum))));
        IrProgram program = builder.Build();
        Certificate countdownCertificate = new Certificate((context, a, b) => context.MkAnd(EqualState(context, a, b, 3),
                context.MkEq(context.MkBVAdd(context.MkZeroExt(1, (BitVecExpr)a[0]), context.MkZeroExt(1, (BitVecExpr)a[1])), context.MkZeroExt(1, (BitVecExpr)a[2]))),
            (_, a, _) => a[0], (context, a, b) => context.MkAnd(EqualState(context, a, b, 3), context.MkEq(a[0], context.MkBV(0, 32)), context.MkEq(a[1], a[2])));

        Certificate callerCertificate = new Certificate((context, a, b) => context.MkAnd(EqualState(context, a, b, 3),
                context.MkBVULE((BitVecExpr)a[1], (BitVecExpr)a[0]), context.MkEq(a[2], a[1])),
            (context, a, _) => Remaining(context, a, 0, 1));

        LoopPair[] pairs = [new LoopPair(outer, outer, callerCertificate), new LoopPair(countdown, countdown, countdownCertificate)];
        Result missing = IrSmtVerifier.CheckInductiveEquivalent(program.Resolve(root.Id), program.Resolve(root.Id), new Plan(pairs), program, program);
        Assert.Equal(ProofStatus.Inconclusive, missing.Status);
        Assert.Contains("invariant preservation", missing.Diagnostic, StringComparison.Ordinal);
        Plan wrong = new Plan(pairs, [new CallCertificate(callee.Id, (context, arguments, value) => context.MkEq(value, context.MkBVAdd((BitVecExpr)arguments[0], context.MkBV(1, 32))))]);
        Result invalid = IrSmtVerifier.CheckInductiveEquivalent(program.Resolve(root.Id), program.Resolve(root.Id), wrong, program, program);
        Assert.Equal(ProofStatus.Inconclusive, invalid.Status);
        Assert.Contains("callee return summary", invalid.Diagnostic, StringComparison.Ordinal);
        Plan plan = new Plan(pairs, [new CallCertificate(callee.Id, (context, arguments, value) => context.MkEq(value, arguments[0]))]);
        IrSmtVerifier.AssertInductiveEquivalent(program.Resolve(root.Id), program.Resolve(root.Id), plan, program, program);

        foreach (uint count in new[] { 0U, 1U, 4U })
        {
            Assert.Equal(U32(count), new IrInterpreter(program).Invoke(root.Id, U32(count)));
            Assert.Equal(U32(count), new IrInterpreter(program).Invoke(callee.Id, U32(count)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CheckInductiveEquivalent_MergedOrReorderedEffectfulCallees_IsInconclusive(bool reorder)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId next = builder.ExternalFunction("Next", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionBuilder callee = builder.Function("Effect", IrType.U32);
        IrVariableId n = callee.Parameter("n", IrType.U32);
        IrVariableId tag = callee.Parameter("tag", IrType.U32);
        IrVariableId i = callee.Local("i", IrType.U32);
        IrVariableId value = callee.Local("value", IrType.U32);
        IrLoopStatement loop = While(Less(Read(i), Read(n)), Assign(value, Call(next, Read(tag))), Assign(i, Add(Read(i), U32(1))));
        callee.Define(Block(Assign(i, U32(0)), Assign(value, Read(tag)), loop, Return(Read(value))));
        IrFunctionBuilder root = builder.Function("Root", IrType.U32);
        IrVariableId saved = root.Local("saved", IrType.U32);
        IrExpression first = Call(callee.Id, U32(1), U32(11));
        IrExpression second = Call(callee.Id, U32(1), U32(reorder ? 22U : 11U));
        root.Define(Block(Return(reorder ? Add(first, second) : Xor(first, second))));
        IrProgram before = builder.Build();
        IrBlock changed = reorder ? Block(Return(Add(second, first))) : Block(Assign(saved, first), Return(Xor(Read(saved), Read(saved))));
        IrProgram after = WithBody(before, root.Id, changed);
        Plan plan = new Plan([new LoopPair(loop, loop, Counter(4, 0, 2))]);
        IrSmtVerifier.AssertInductiveEquivalent(before.Resolve(root.Id), before.Resolve(root.Id), plan, before, before);
        Result proof = IrSmtVerifier.CheckInductiveEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), plan, before, after);
        Assert.Equal(ProofStatus.Inconclusive, proof.Status);
        Assert.Contains("function exit", proof.Diagnostic, StringComparison.Ordinal);

        foreach (IrProgram program in new[] { before, after })
        {
            uint count = 0;
            IrSmtVerifier.AssertMatchesInterpreter(program, root.Id, [], 1, (_, _) => U32(count++));
        }
    }

    [Fact]
    public void Optimize_LoopConditionCallsLoopingPredicate_ProvesEquivalence()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder predicate = builder.Function("Predicate", IrType.Bool);
        IrVariableId n = predicate.Parameter("n", IrType.U32);
        IrVariableId position = predicate.Parameter("position", IrType.U32);
        IrVariableId i = predicate.Local("i", IrType.U32);
        IrLoopStatement spin = While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1))));
        predicate.Define(Block(Assign(i, U32(0)), spin, Return(Less(Read(position), Read(n)))));
        IrFunctionBuilder root = builder.Function("Root", IrType.U32);
        IrVariableId limit = root.Parameter("limit", IrType.U32);
        IrVariableId counter = root.Local("i", IrType.U32);
        IrLoopStatement loop = While(Call(predicate.Id, Read(limit), Read(counter)), Assign(counter, Add(Read(counter), U32(1))));
        root.Define(Block(Assign(counter, U32(0)), loop, Return(Read(counter))));
        IrProgram before = builder.Build();
        IrProgram after = IrOptimizer.Optimize(before);
        IrLoopStatement spinAfter = after.Resolve(predicate.Id).Body.Statements.OfType<IrLoopStatement>().Single();
        IrLoopStatement loopAfter = after.Resolve(root.Id).Body.Statements.OfType<IrLoopStatement>().Single();
        Plan plan = new Plan([new LoopPair(spin, spinAfter, Counter(3, 0, 2)), new LoopPair(loop, loopAfter, Counter(2, 0, 1))],
            [new CallCertificate(predicate.Id, (context, arguments, value) => context.MkEq(value, context.MkBVULT((BitVecExpr)arguments[1], (BitVecExpr)arguments[0])))]);

        IrSmtVerifier.AssertInductiveEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), plan, before, after);

        foreach (uint count in new[] { 0U, 1U, 3U })
            Assert.Equal(U32(count), new IrInterpreter(after).Invoke(root.Id, U32(count)));
    }

    [Fact]
    public void CheckInductiveEquivalent_LoopingCalleeCallsLoopingCallee_ProvesEquivalence()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder leaf = builder.Function("Leaf", IrType.U32);
        IrVariableId n = leaf.Parameter("n", IrType.U32);
        IrVariableId i = leaf.Local("i", IrType.U32);
        IrLoopStatement inner = While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1))));
        leaf.Define(Block(Assign(i, U32(0)), inner, Return(Read(i))));
        IrFunctionBuilder middle = builder.Function("Middle", IrType.U32);
        IrVariableId limit = middle.Parameter("limit", IrType.U32);
        IrVariableId j = middle.Local("i", IrType.U32);
        IrVariableId sum = middle.Local("sum", IrType.U32);
        IrLoopStatement outer = While(Less(Read(j), Read(limit)), Assign(sum, Add(Read(sum), Call(leaf.Id, U32(1)))), Assign(j, Add(Read(j), U32(1))));
        middle.Define(Block(Assign(j, U32(0)), Assign(sum, U32(0)), outer, Return(Read(sum))));
        IrFunctionBuilder root = builder.Function("Root", IrType.U32);
        IrVariableId input = root.Parameter("input", IrType.U32);
        root.Define(Block(Return(Call(middle.Id, Read(input)))));
        IrProgram before = builder.Build();
        IrProgram after = IrOptimizer.Optimize(before);
        IrLoopStatement a = after.Resolve(leaf.Id).Body.Statements.OfType<IrLoopStatement>().Single();
        IrLoopStatement b = after.Resolve(middle.Id).Body.Statements.OfType<IrLoopStatement>().Single();
        Certificate middleCertificate = new Certificate((context, left, right) => context.MkAnd(EqualState(context, left, right, 3),
                context.MkBVULE((BitVecExpr)left[1], (BitVecExpr)left[0]), context.MkEq(left[2], left[1])),
            (context, left, _) => Remaining(context, left, 0, 1),
            (context, left, right) => context.MkAnd(EqualState(context, left, right, 3), context.MkEq(left[1], left[0]), context.MkEq(left[2], left[0])));

        Plan plan = new Plan([new LoopPair(inner, a, Counter(2, 0, 1)), new LoopPair(outer, b, middleCertificate)],
        [
            new CallCertificate(leaf.Id, (context, arguments, value) => context.MkEq(value, arguments[0])),
            new CallCertificate(middle.Id, (context, arguments, value) => context.MkEq(value, arguments[0]))
        ]);

        Result proof = IrSmtVerifier.CheckInductiveEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), plan, before, after);
        Assert.Equal(ProofStatus.ProvenEquivalent, proof.Status);
        Assert.Contains("2 certified defined callees", proof.Diagnostic, StringComparison.Ordinal);
        Assert.Equal(U32(5), new IrInterpreter(after).Invoke(root.Id, U32(5)));
    }

    private static Certificate Counter(int count, int limit, int index) => new Certificate((context, a, b) =>
            context.MkAnd(EqualState(context, a, b, count), context.MkBVULE((BitVecExpr)a[index], (BitVecExpr)a[limit])),
        (context, a, _) => Remaining(context, a, limit, index),
        (context, a, b) => context.MkAnd(EqualState(context, a, b, count), context.MkEq(a[index], a[limit])));

    private static BoolExpr EqualState(Context context, IReadOnlyList<Expr> a, IReadOnlyList<Expr> b, int count) => context.MkAnd(Enumerable.Range(0, count).Select(index => context.MkEq(a[index], b[index])).ToArray());

    private static BitVecExpr Remaining(Context context, IReadOnlyList<Expr> a, int limit, int index) => context.MkBVSub((BitVecExpr)a[limit], (BitVecExpr)a[index]);

    private static IrProgram WithBody(IrProgram program, IrFunctionId id, IrBlock body)
    {
        IrFunction old = program.Resolve(id);
        IrCallable[] callables = program.Callables.ToArray();
        callables[id.Value] = new IrFunction(old.Name, old.ReturnType, old.Parameters, old.Locals, body);
        return new IrProgram(callables, program.Data, program.Records, program.TextEncoding);
    }
}