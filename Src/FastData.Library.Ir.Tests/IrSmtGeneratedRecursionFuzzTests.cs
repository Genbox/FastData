using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrSmtCompositionalVerifier;
using static IrSmtGeneratedProofFuzzTests;

public sealed class IrSmtGeneratedRecursionFuzzTests
{
    [Theory]
    [InlineData(19)]
    [InlineData(47)]
    [InlineData(97)]
    public void CheckInductiveEquivalent_GeneratedMutualRecursion_UsesRankingSummaries(int seed)
    {
        Random random = new Random(seed);

        for (int members = 1; members <= 3; members++)
        {
            try
            {
                IrProgramBuilder builder = new IrProgramBuilder();
                IrFunctionBuilder[] functions = Enumerable.Range(0, members).Select(index => builder.Function("Member" + index, IrType.U32)).ToArray();
                uint basis = (uint)random.Next(16);
                uint[] steps = Enumerable.Range(0, members).Select(_ => (uint)random.Next(1, 16)).ToArray();

                for (int index = 0; index < members; index++)
                {
                    IrVariableId n = functions[index].Parameter("n", IrType.U32);
                    IrVariableId i = functions[index].Local("i", IrType.U32);
                    List<IrStatement> body = [Assign(i, U32(0))];
                    if (members == 3)
                        body.Add(While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), U32(1)))));

                    body.Add(If(Equal(Read(n), U32(0)), Return(U32(basis))));
                    body.Add(Return(Add(Call(functions[(index + 1) % members].Id, Add(Subtract(Read(n), U32(1)), U32(0))), U32(steps[index]))));
                    functions[index].Define(new IrBlock(body.ToArray()));
                }

                IrProgram before = builder.Build();
                IrProgram once = IrOptimizer.Optimize(before);
                IrProgram twice = IrOptimizer.Optimize(once);

                Plan MakePlan(IrProgram after)
                {
                    List<LoopPair> loops = [];

                    if (members == 3)
                    {
                        foreach (IrFunctionBuilder declaration in functions)
                        {
                            IrFunction a = before.Resolve(declaration.Id), b = after.Resolve(declaration.Id);
                            int ai = Variable(a, "i"), bi = Variable(b, "i");
                            Certificate certificate = new Certificate((context, x, y) => context.MkAnd(context.MkEq(x[0], y[0]), context.MkEq(x[ai], y[bi]), context.MkBVULE((BitVecExpr)x[ai], (BitVecExpr)x[0])),
                                (context, x, _) => context.MkBVSub((BitVecExpr)x[0], (BitVecExpr)x[ai]));

                            loops.Add(new LoopPair(IrSmtTraversal.LoopOccurrences(a.Body).Single(), IrSmtTraversal.LoopOccurrences(b.Body).Single(), certificate, a, b));
                        }
                    }

                    return new Plan(loops, Recursion: functions.Select(function => new RecursiveCertificate(function.Id, (_, arguments) => arguments[0])).ToArray());
                }

                foreach (IrProgram after in new[] { once, twice })
                {
                    Plan plan = MakePlan(after);
                    Result proof = IrSmtVerifier.CheckInductiveEquivalent(before.Resolve(functions[0].Id), after.Resolve(functions[0].Id), plan, before, after);
                    Assert.True(proof.Status == ProofStatus.ProvenEquivalent, $"seed={seed}, members={members}\n{proof.Diagnostic}");

                    for (uint n = 0; n < 12; n++)
                    {
                        uint expected = basis;
                        for (uint i = 0; i < n; i++)
                            expected += steps[i % members];

                        foreach (IrProgram program in new[] { before, after })
                            Assert.Equal(U32(expected), new IrTestInterpreter(program).Invoke(functions[0].Id, [U32(n)]));
                    }
                }

                IrFunction last = before.Resolve(functions[^1].Id);

                IrBlock ChangeBase(IrBlock block) => new IrBlock(block.Statements.Select(statement => statement is IrIfStatement branch
                    ? new IrIfStatement(branch.Condition, Block(Return(U32(basis + 1))), branch.IfFalse)
                    : statement).ToArray());

                IrFunction changed = new IrFunction(last.Name, last.ReturnType, last.Parameters, last.Locals, ChangeBase(last.Body));
                IrProgram mutant = new IrProgram(before.Callables.Select((callable, index) => index == functions[^1].Id.Value ? changed : callable).ToArray());
                Result rejected = IrSmtVerifier.CheckInductiveEquivalent(before.Resolve(functions[0].Id), mutant.Resolve(functions[0].Id), MakePlan(mutant), before, mutant);
                Assert.Equal(ProofStatus.Inconclusive, rejected.Status);
                uint witness = (uint)(members - 1);
                Assert.NotEqual(new IrTestInterpreter(before).Invoke(functions[0].Id, [U32(witness)]), new IrTestInterpreter(mutant).Invoke(functions[0].Id, [U32(witness)]));
                Plan valid = MakePlan(before);
                Plan badRank = valid with { Recursion = valid.Recursion!.Select(certificate => certificate with { Rank = (context, _) => context.MkBV(0, 32) }).ToArray() };
                Assert.Equal(ProofStatus.Inconclusive, IrSmtVerifier.CheckInductiveEquivalent(before.Resolve(functions[0].Id), before.Resolve(functions[0].Id), badRank, before, before).Status);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"Inductive fuzz seed={seed}, members={members}", exception);
            }
        }
    }
}