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

public sealed class IrOptimizerRecursiveSmtTests
{
    [Fact]
    public void CheckInductiveEquivalent_FailedMutualMember_PublishesNoGroupSummary()
    {
        (IrProgram before, IrFunctionId first, IrFunctionId second, Plan plan) = Mutual();
        IrExpression n = Read(new IrVariableId(0, IrType.U32));
        IrProgram after = WithBody(before, second, Block(If(Equal(n, U32(0)), Return(U32(1))),
            Return(Add(Call(first, Subtract(n, U32(1))), U32(1)))));

        Result result = IrSmtVerifier.CheckInductiveEquivalent(before.Resolve(first), after.Resolve(first), plan, before, after);
        Assert.Equal(ProofStatus.Inconclusive, result.Status);
        Assert.Contains("no member summary was published", result.Diagnostic, StringComparison.Ordinal);
        Assert.Contains("function exit", result.Diagnostic, StringComparison.Ordinal);
        Assert.Equal(U32(0), new IrInterpreter(before).Invoke(first, U32(0)));
        Assert.Equal(U32(1), new IrInterpreter(after).Invoke(first, U32(0)));
    }

    [Fact]
    public void AssertInductiveEquivalent_BranchingRecursion_ChecksBothDecreasingCalls()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder fibonacci = builder.Function("Fibonacci", IrType.U32);
        IrVariableId n = fibonacci.Parameter("n", IrType.U32);
        fibonacci.Define(Block(If(Less(Read(n), U32(2)), Return(Read(n))),
            Return(Add(Call(fibonacci.Id, Subtract(Read(n), U32(1))), Call(fibonacci.Id, Subtract(Read(n), U32(2)))))));

        IrProgram before = builder.Build();
        IrProgram after = IrOptimizer.Optimize(before);
        Plan plan = new Plan([], Recursion: [new RecursiveCertificate(fibonacci.Id, (_, arguments) => arguments[0])]);
        IrSmtVerifier.AssertInductiveEquivalent(before.Resolve(fibonacci.Id), after.Resolve(fibonacci.Id), plan, before, after);

        foreach ((uint input, uint expected) in new[] { (0U, 0U), (1U, 1U), (2U, 1U), (5U, 5U) })
            Assert.Equal(U32(expected), new IrInterpreter(after).Invoke(fibonacci.Id, U32(input)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void CheckInductiveEquivalent_InvalidRecursiveRank_IsInconclusive(int kind)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Progress", IrType.U32);
        IrVariableId n = function.Parameter("n", IrType.U32);
        IrStatement recurse = Return(Call(function.Id, Subtract(Read(n), U32(1))));
        function.Define(kind == 3 ? Block(recurse) : Block(If(Equal(Read(n), U32(0)), Return(U32(0))), recurse));
        IrProgram program = builder.Build();
        Func<Context, IReadOnlyList<Expr>, Expr>? rank = kind switch
        {
            0 => null,
            1 => (context, _) => context.MkInt(0),
            2 => (context, _) => context.MkInt(-1),
            _ => (_, arguments) => arguments[0]
        };

        Result result = IrSmtVerifier.CheckInductiveEquivalent(program.Resolve(function.Id), program.Resolve(function.Id),
            new Plan([], Recursion: [new RecursiveCertificate(function.Id, rank)]), program, program);

        Assert.Equal(ProofStatus.Inconclusive, result.Status);
        string obligation = kind switch { 0 => "ranking certificate", 2 => "nonnegativity", _ => "strict rank decrease" };
        Assert.Contains(obligation, result.Diagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void CheckInductiveEquivalent_MutualRecursion_UsesCommonRankingDomain()
    {
        (IrProgram before, IrFunctionId first, _, Plan plan) = Mutual();
        int[] ranks = new int[2];
        int[] entries = new int[2];
        int[] returns = new int[2];
        Plan captured = new Plan(plan.Loops, plan.Calls!.Select(certificate => new CallCertificate(certificate.Function, (context, arguments, value) =>
        {
            returns[certificate.Function.Value]++;
            return certificate.Returns(context, arguments, value);
        })).ToArray(), plan.Recursion!.Select(certificate => new RecursiveCertificate(certificate.Function, (context, arguments) =>
        {
            ranks[certificate.Function.Value]++;
            return certificate.Rank!(context, arguments);
        }, (context, _) =>
        {
            entries[certificate.Function.Value]++;
            return context.MkTrue();
        })).ToArray());

        IrProgram after = IrOptimizer.Optimize(before);
        Result result = IrSmtVerifier.CheckInductiveEquivalent(before.Resolve(first), after.Resolve(first), captured, before, after);
        Assert.Equal(ProofStatus.ProvenEquivalent, result.Status);
        Assert.Equal(new[] { 1, 1 }, ranks);
        Assert.Equal(new[] { 1, 1 }, entries);
        Assert.Equal(new[] { 1, 1 }, returns);
        Assert.Contains("2 certified defined callees", result.Diagnostic, StringComparison.Ordinal);

        foreach (uint value in new[] { 0U, 1U, 5U })
            Assert.Equal(U32(value), new IrInterpreter(after).Invoke(first, U32(value)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CheckInductiveEquivalent_RecursiveCallsInLoops_RequiresInvocationInvariant(bool linked)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Countdown", IrType.U32);
        IrVariableId n = function.Parameter("n", IrType.U32);
        IrLoopStatement loop = While(Greater(Read(n), U32(0)), Assign(n, Subtract(Read(n), U32(1))), Return(Call(function.Id, Read(n))));
        function.Define(Block(loop, Return(U32(0))));
        IrProgram program = builder.Build();
        int invocations = 0;
        int invariants = 0;
        int ranks = 0;
        Func<Context, IReadOnlyList<Expr>, IReadOnlyList<Expr>, IReadOnlyList<Expr>, IReadOnlyList<Expr>, BoolExpr>? invocation = linked
            ? (context, originalA, originalB, a, b) =>
            {
                invocations++;
                return context.MkAnd(context.MkBVULE((BitVecExpr)a[0], (BitVecExpr)originalA[0]), context.MkBVULE((BitVecExpr)b[0], (BitVecExpr)originalB[0]));
            }
            : null;

        Certificate certificate = new Certificate((context, a, b) =>
            {
                invariants++;
                return context.MkEq(a[0], b[0]);
            },
            (_, a, _) =>
            {
                ranks++;
                return a[0];
            }, InvocationInvariant: invocation);

        Plan plan = new Plan([new LoopPair(loop, loop, certificate)], Recursion: [new RecursiveCertificate(function.Id, (_, arguments) => arguments[0])]);
        Result result = IrSmtVerifier.CheckInductiveEquivalent(program.Resolve(function.Id), program.Resolve(function.Id), plan, program, program);
        Assert.Equal(linked ? ProofStatus.ProvenEquivalent : ProofStatus.Inconclusive, result.Status);
        Assert.Equal(linked ? 1 : 0, invocations);
        Assert.Equal(1, invariants);
        Assert.Equal(1, ranks);
        if (!linked)
            Assert.Contains("recursive call strict rank decrease", result.Diagnostic, StringComparison.Ordinal);

        Assert.Equal(U32(0), new IrInterpreter(program).Invoke(function.Id, U32(4)));
    }

    [Fact]
    public void CheckInductiveEquivalent_RecursiveCallBreakingEntryInvariant_IsInconclusive()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder function = builder.Function("Count", IrType.U32);
        IrVariableId n = function.Parameter("n", IrType.U32);
        function.Define(Block(If(Equal(Read(n), U32(0)), Return(U32(0))), Return(Call(function.Id, Subtract(Read(n), U32(1))))));
        IrProgram program = builder.Build();
        Plan plan = new Plan([], Recursion:
        [
            new RecursiveCertificate(function.Id, (_, arguments) => arguments[0],
                (context, arguments) => context.MkBVUGT((BitVecExpr)arguments[0], context.MkBV(0, 32)))
        ]);

        Result result = IrSmtVerifier.CheckInductiveEquivalent(program.Resolve(function.Id), program.Resolve(function.Id), plan, program, program);
        Assert.Equal(ProofStatus.Inconclusive, result.Status);
        Assert.Contains("recursive call entry invariant", result.Diagnostic, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CheckInductiveEquivalent_RecursiveEntryInvariant_IsCheckedAtCallSites(bool masked)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder count = builder.Function("Count", IrType.U32);
        IrVariableId n = count.Parameter("n", IrType.U32);
        count.Define(Block(If(Equal(Read(n), U32(0)), Return(U32(0))), Return(Add(Call(count.Id, Subtract(Read(n), U32(1))), U32(1)))));
        IrFunctionBuilder root = builder.Function("Root", IrType.U32);
        IrVariableId value = root.Parameter("value", IrType.U32);
        root.Define(Block(Return(Call(count.Id, masked ? And(Read(value), U32(3)) : Read(value)))));
        IrProgram program = builder.Build();
        Plan plan = new Plan([], [ReturnsArgument(count.Id)], [
            new RecursiveCertificate(count.Id, (_, arguments) => arguments[0],
                (context, arguments) => context.MkBVULE((BitVecExpr)arguments[0], context.MkBV(3, 32)))
        ]);

        Result result = IrSmtVerifier.CheckInductiveEquivalent(program.Resolve(root.Id), program.Resolve(root.Id), plan, program, program);
        Assert.Equal(masked ? ProofStatus.ProvenEquivalent : ProofStatus.Inconclusive, result.Status);
        if (!masked)
            Assert.Contains("defined call entry invariant", result.Diagnostic, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(IrTextEncoding.Utf8)]
    [InlineData(IrTextEncoding.Utf16)]
    public void Optimize_RecursiveStringReturn_PreservesNullableEncodedText(IrTextEncoding encoding)
    {
        IrProgramBuilder builder = new IrProgramBuilder(encoding);
        IrFunctionBuilder identity = builder.Function("Identity", IrType.String);
        IrVariableId n = identity.Parameter("n", IrType.U32);
        IrVariableId text = identity.Parameter("text", IrType.String);
        identity.Define(Block(If(Equal(Read(n), U32(0)), Return(Read(text))),
            Return(Call(identity.Id, Subtract(Read(n), U32(1)), Read(text)))));

        IrFunctionBuilder root = builder.Function("Root", IrType.String);
        IrVariableId count = root.Parameter("count", IrType.U32);
        IrVariableId input = root.Parameter("input", IrType.String);
        root.Define(Block(Return(Call(identity.Id, Read(count), Read(input)))));
        IrProgram before = builder.Build();
        IrProgram after = IrOptimizer.Optimize(before);
        Plan plan = new Plan([], [new CallCertificate(identity.Id, (context, arguments, value) => context.MkEq(value, arguments[1]))],
            [new RecursiveCertificate(identity.Id, (_, arguments) => arguments[0])]);

        IrSmtVerifier.AssertInductiveEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), plan, before, after);
        IrLiteral[] values = [new IrNullLiteral(IrType.String), new IrStringLiteral(""), new IrStringLiteral("a\0😀")];

        foreach (IrLiteral value in values)
            Assert.Equal(value, new IrInterpreter(after).Invoke(root.Id, U32(3), value));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CheckInductiveEquivalent_RecursiveSummaries_PreservesEffectsBeforeTraps(bool reorder)
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionId mark = builder.ExternalFunction("Mark", new IrFunctionSignature(IrType.U32, [IrType.U32]));
        IrFunctionBuilder function = builder.Function("Trace", IrType.U32);
        IrVariableId n = function.Parameter("n", IrType.U32);
        IrVariableId divisor = function.Parameter("divisor", IrType.U32);
        IrVariableId value = function.Local("value", IrType.U32);
        IrStatement effect = Assign(value, Call(mark, Read(n)));
        IrStatement trap = Assign(value, Divide(U32(1), Read(divisor)));
        IrStatement recurse = Return(Add(Read(value), Call(function.Id, Subtract(Read(n), U32(1)), Read(divisor))));
        function.Define(Block(If(Equal(Read(n), U32(0)), Return(U32(0))), effect, trap, recurse));
        IrProgram before = builder.Build();
        IrProgram after = reorder
            ? WithBody(before, function.Id, Block(If(Equal(Read(n), U32(0)), Return(U32(0))), trap, effect, recurse))
            : IrOptimizer.Optimize(before);

        Plan plan = new Plan([], Recursion: [new RecursiveCertificate(function.Id, (_, arguments) => arguments[0])]);
        Result result = IrSmtVerifier.CheckInductiveEquivalent(before.Resolve(function.Id), after.Resolve(function.Id), plan, before, after);
        Assert.Equal(reorder ? ProofStatus.Inconclusive : ProofStatus.ProvenEquivalent, result.Status);
        if (reorder)
            Assert.Contains("function exit", result.Diagnostic, StringComparison.Ordinal);

        List<uint> calls = new List<uint>();
        IrInterpreter interpreter = new IrInterpreter(before, (_, arguments) =>
        {
            calls.Add(((IrU32Literal)arguments[0]).Value);
            return U32(99);
        });

        Assert.Throws<DivideByZeroException>(() => interpreter.Invoke(function.Id, U32(2), U32(0)));
        Assert.Equal(new[] { 2U }, calls);
        calls.Clear();
        Assert.Equal(U32(3), interpreter.Invoke(function.Id, U32(3), U32(1)));
        Assert.Equal(new[] { 3U, 2U, 1U }, calls);
    }

    [Fact]
    public void CheckInductiveEquivalent_SelfRecursion_ProvesUnboundedReturnSummary()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder count = builder.Function("Count", IrType.U32);
        IrVariableId n = count.Parameter("n", IrType.U32);
        count.Define(Block(If(Equal(Read(n), U32(0)), Return(U32(0))), Return(Add(Call(count.Id, Subtract(Read(n), U32(1))), U32(1)))));
        IrFunctionBuilder root = builder.Function("Root", IrType.U32);
        IrVariableId input = root.Parameter("input", IrType.U32);
        root.Define(Block(Return(Add(Call(count.Id, Read(input)), U32(7)))));
        IrProgram before = builder.Build();
        IrProgram after = IrOptimizer.Optimize(before);
        Plan plan = new Plan([], [ReturnsArgument(count.Id)], [new RecursiveCertificate(count.Id, (_, arguments) => arguments[0])]);
        Result result = IrSmtVerifier.CheckInductiveEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), plan, before, after);
        Assert.Equal(ProofStatus.ProvenEquivalent, result.Status);
        Assert.Contains("1 recursive groups", result.Diagnostic, StringComparison.Ordinal);
        Assert.Contains("No iteration or call-depth bound", result.Diagnostic, StringComparison.Ordinal);

        foreach (uint value in new[] { 0U, 1U, 5U })
        {
            foreach (IrProgram program in new[] { before, after })
                Assert.Equal(U32(value + 7), new IrInterpreter(program).Invoke(root.Id, U32(value)));
        }
    }

    private static (IrProgram Program, IrFunctionId First, IrFunctionId Second, Plan Plan) Mutual()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder first = builder.Function("First", IrType.U32);
        IrVariableId n = first.Parameter("n", IrType.U32);
        IrFunctionBuilder second = builder.Function("Second", IrType.U32);
        IrVariableId m = second.Parameter("n", IrType.U32);
        first.Define(Block(Return(Call(second.Id, Read(n)))));
        second.Define(Block(If(Equal(Read(m), U32(0)), Return(U32(0))), Return(Add(Call(first.Id, Subtract(Read(m), U32(1))), U32(1)))));
        Plan plan = new Plan([], [ReturnsArgument(first.Id), ReturnsArgument(second.Id)],
        [
            new RecursiveCertificate(first.Id, (context, arguments) => context.MkBVAdd(Twice(context, arguments), context.MkBV(1, 33))),
            new RecursiveCertificate(second.Id, Twice)
        ]);

        return (builder.Build(), first.Id, second.Id, plan);
    }

    private static BitVecExpr Twice(Context context, IReadOnlyList<Expr> arguments) => context.MkBVMul(context.MkZeroExt(1, (BitVecExpr)arguments[0]), context.MkBV(2, 33));

    private static CallCertificate ReturnsArgument(IrFunctionId id) => new CallCertificate(id, (context, arguments, value) => context.MkEq(value, arguments[0]));

    private static IrProgram WithBody(IrProgram program, IrFunctionId id, IrBlock body)
    {
        IrFunction original = program.Resolve(id);
        IrCallable[] callables = program.Callables.ToArray();
        callables[id.Value] = new IrFunction(original.Name, original.ReturnType, original.Parameters, original.Locals, body);
        return new IrProgram(callables, program.Data, program.Records, program.TextEncoding);
    }
}