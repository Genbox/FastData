using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrSmtCompositionalVerifier;

public sealed class IrSmtGeneratedProofFuzzTests
{
    [Theory]
    [InlineData(17)]
    [InlineData(43)]
    [InlineData(91)]
    public void Optimize_GeneratedCallsAndLoops_ProvesInductiveEquivalence(int seed)
    {
        Random random = new Random(seed);

        for (int shape = 0; shape < 4; shape++)
        {
            try
            {
                uint step = (uint)random.Next(1, 16);
                IrProgramBuilder builder = new IrProgramBuilder();
                IrFunctionBuilder root = builder.Function("Root", IrType.U32);
                IrVariableId rn = root.Parameter("n", IrType.U32);
                IrVariableId rm = root.Parameter("m", IrType.U32);
                IrVariableId rb = root.Parameter("control", IrType.Bool);
                IrFunctionBuilder helper = builder.Function("Helper", IrType.U32);
                IrVariableId n = helper.Parameter("n", IrType.U32);
                IrVariableId m = helper.Parameter("m", IrType.U32);
                IrVariableId control = helper.Parameter("control", IrType.Bool);
                IrVariableId i = helper.Local("i", IrType.U32);
                IrVariableId j = helper.Local("j", IrType.U32);
                IrVariableId sum = helper.Local("sum", IrType.U32);

                IrStatement[] Update(IrVariableId counter) =>
                [
                    Assign(counter, Add(Read(counter), U32(1))), Assign(sum, Add(Read(sum), Add(U32(step), U32(0)))),
                    If(AndAlso(Read(control), Equal(Read(counter), U32(1))), new IrContinueStatement()),
                    If(AndAlso(Read(control), Equal(Read(counter), U32(2))), new IrBreakStatement())
                ];

                IrLoopStatement inner = While(Less(Read(j), Read(m)), Update(j));
                IrLoopStatement outer = shape == 1
                    ? While(Less(Read(i), Read(n)), Assign(j, U32(0)), inner, Assign(i, Add(Read(i), U32(1))))
                    : While(Less(Read(i), Read(n)), Update(i));

                List<IrStatement> body = [Assign(i, U32(0)), Assign(j, U32(0)), Assign(sum, U32(0))];
                body.Add(shape == 3 ? IfElse(Read(control), Block(outer), Block(outer)) : outer);
                if (shape == 2)
                    body.Add(inner);

                body.Add(Return(Read(sum)));
                helper.Define(new IrBlock(body.ToArray()));
                root.Define(Block(Return(Add(Call(helper.Id, Read(rn), Read(rm), Read(rb)), U32(0)))));
                IrProgram before = builder.Build();
                IrProgram once = IrOptimizer.Optimize(before);
                IrProgram twice = IrOptimizer.Optimize(once);

                foreach (IrProgram after in new[] { once, twice })
                {
                    IrFunction a = before.Resolve(helper.Id);
                    IrFunction b = after.Resolve(helper.Id);
                    IrLoopStatement[] left = IrSmtTraversal.LoopOccurrences(a.Body).ToArray();
                    IrLoopStatement[] right = IrSmtTraversal.LoopOccurrences(b.Body).ToArray();
                    Assert.Equal(left.Length, right.Length);
                    LoopPair[] pairs = left.Select((loop, index) =>
                    {
                        string counter = ((IrVariableExpression)((IrBinaryExpression)loop.Condition).Left).VariableId == i ? "i" : "j";
                        string limit = counter == "i" ? "n" : "m";
                        int ai = Variable(a, counter), an = Variable(a, limit);

                        BoolExpr Relation(Context context, IReadOnlyList<Expr> x, IReadOnlyList<Expr> y) => context.MkAnd(
                            a.Parameters.Concat(a.Locals).Select((variable, v) => (variable, v))
                             .Where(pair => b.Parameters.Concat(b.Locals).Any(variable => variable.Name == pair.variable.Name))
                             .Select(pair => context.MkEq(x[pair.v], y[Variable(b, pair.variable.Name)]))
                             .Append(context.MkBVULE((BitVecExpr)x[ai], (BitVecExpr)x[an])).ToArray());

                        return new LoopPair(loop, right[index], new Certificate(Relation,
                            (context, x, _) => context.MkBVSub((BitVecExpr)x[an], (BitVecExpr)x[ai])), a, b);
                    }).ToArray();

                    Result proof = IrSmtVerifier.CheckInductiveEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), new Plan(pairs), before, after);
                    Assert.True(proof.Status == ProofStatus.ProvenEquivalent, $"seed={seed}, shape={shape}\n{proof.Diagnostic}");

                    IrLiteral[][] cases = (from x in Enumerable.Range(0, 4)
                                           from y in Enumerable.Range(0, 4)
                                           from flag in new[] { false, true }
                                           select new IrLiteral[] { U32((uint)x), U32((uint)y), Bool(flag) }).ToArray();

                    foreach (IrLiteral[] arguments in cases)
                        Assert.Equal(new IrTestInterpreter(before).Invoke(root.Id, arguments), new IrTestInterpreter(after).Invoke(root.Id, arguments));

                    IrSmtVerifier.AssertMatchesInterpreterCases(before, root.Id, cases, 4);
                    IrSmtVerifier.AssertMatchesInterpreterCases(after, root.Id, cases, 4, assumeSourceReadStability: false);
                }
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"Inductive fuzz seed={seed}, shape={shape}", exception);
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"seed={seed}: full inductive proofs for generated acyclic callees, single/nested/sequential/branch loops, once and twice optimization; concrete execution and bounded replay checked separately.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AssertInductiveEquivalent_PreparedLoopHeadsAndOppositeBranches_ProvesEquivalence(bool prepared)
    {
        IrVariableId n = new IrVariableId(0, IrType.U32);
        IrVariableId flag = new IrVariableId(1, IrType.Bool);
        IrVariableId i = new IrVariableId(2, IrType.U32);
        IrVariableId condition = new IrVariableId(3, IrType.Bool);
        IrExpression guard = Less(Read(i), Read(n));
        IrLoopStatement first = While(guard, Assign(i, Add(Read(i), U32(1))));
        IrLoopStatement second = prepared
            ? While(Bool(true), Assign(condition, guard), If(Not(Read(condition)), new IrBreakStatement()), Assign(i, Add(Read(i), U32(1))))
            : While(Bool(true), If(Not(guard), new IrBreakStatement()), Assign(i, Add(Read(i), U32(1))));

        IrVariable[] parameters = [new IrVariable("n", IrType.U32), new IrVariable("flag", IrType.Bool)];
        IrVariable[] locals = [new IrVariable("i", IrType.U32), new IrVariable("condition", IrType.Bool)];
        IrFunction before = new IrFunction("Aligned", IrType.U32, parameters, locals,
            Block(Assign(i, U32(0)), IfElse(Read(flag), Block(first), Block(first)), Return(Read(i))));

        IrFunction after = new IrFunction("Aligned", IrType.U32, parameters, locals,
            Block(Assign(i, U32(0)), IfElse(Not(Read(flag)), Block(second), Block(second)), Return(Read(i))));

        Certificate certificate = new Certificate((context, a, b) => context.MkAnd(context.MkEq(a[0], b[0]), context.MkEq(a[1], b[1]), context.MkEq(a[2], b[2]), context.MkBVULE((BitVecExpr)a[2], (BitVecExpr)a[0])),
            (context, a, _) => context.MkBVSub((BitVecExpr)a[0], (BitVecExpr)a[2]));

        IrSmtVerifier.AssertInductiveEquivalent(before, after, new Plan([new LoopPair(first, second, certificate, before, after)]));

        foreach (uint value in new[] { 0U, 1U, 5U })
        {
            foreach (bool branch in new[] { false, true })
            {
                foreach (IrFunction function in new[] { before, after })
                    Assert.Equal(U32(value), new IrTestInterpreter(new IrProgram([function])).Invoke(new IrFunctionId(0, IrType.U32), [U32(value), Bool(branch)]));
            }
        }
    }

    [Fact]
    public void AssertInductiveEquivalent_TerminalLoopReturn_SuppliesCallPostcondition()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder root = builder.Function("Root", IrType.Bool);
        IrFunctionBuilder callee = builder.Function("Callee", IrType.U32);
        IrLoopStatement loop = While(Bool(true), Return(U32(42)));
        callee.Define(Block(loop));
        root.Define(Block(Return(Equal(Call(callee.Id), U32(42)))));
        IrProgram program = builder.Build();
        IrFunction function = program.Resolve(callee.Id);
        Plan plan = new Plan([new LoopPair(loop, loop, new Certificate((context, _, _) => context.MkTrue(), (context, _, _) => context.MkBV(0, 8)), function, function)],
            [new CallCertificate(callee.Id, (context, _, value) => context.MkEq(value, context.MkBV(42, 32)))]);

        IrSmtVerifier.AssertInductiveEquivalent(program.Resolve(root.Id), program.Resolve(root.Id), plan, program, program);
        Assert.Equal(Bool(true), new IrTestInterpreter(program).Invoke(root.Id, []));
    }

    internal static int Variable(IrFunction function, string name) => function.Parameters.Concat(function.Locals).Select((variable, index) => (variable, index)).Single(pair => pair.variable.Name == name).index;
}