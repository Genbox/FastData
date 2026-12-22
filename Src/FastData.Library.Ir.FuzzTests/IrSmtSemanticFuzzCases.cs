using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

internal static class IrSmtSemanticFuzzCases
{
    internal static void Run(int seed, VerifierFuzzChecks checks)
    {
        Cutoffs(seed, checks);

        for (int family = 0; family < 3; family++)
        {
            try { EffectsAndTraps(seed, family, checks); }
            catch (Exception exception) { throw new InvalidOperationException($"Verifier semantic fuzz seed={seed}, family={family}", exception); }
        }
    }

    private static void Cutoffs(int seed, VerifierFuzzChecks checks)
    {
        const int bound = 3;
        IrVariableId n = new IrVariableId(0, IrType.U8);
        IrVariableId i = new IrVariableId(1, IrType.U8);
        IrFunction before = new IrFunction("Cutoff", IrType.U8, [new IrVariable("n", IrType.U8)], [new IrVariable("i", IrType.U8)],
            Block(Assign(i, new IrU8Literal(0)), While(Less(Read(i), Read(n)), Assign(i, Add(Read(i), new IrU8Literal(1)))), Return(Read(i))));

        IrFunction once = IrOptimizer.Optimize(before);
        IrFunction twice = IrOptimizer.Optimize(once);

        foreach (IrFunction function in new[] { before, once, twice })
        {
            using Context context = new Context();
            IrSmtEncoder inputs = new IrSmtEncoder(context);
            IrSmtFunctionEncoder.Outcome[] encodings = [new IrSmtFunctionEncoder(context, inputs, maxLoopIterations: bound).Encode(function), new IrSmtBoundedEncoder(context, inputs, bound).Encode(function)];
            BitVecExpr parameter = (BitVecExpr)inputs.Encode(Read(n)).Result;

            for (int row = 0; row <= byte.MaxValue; row++)
            {
                bool cutoff = row > bound;

                // Independent concrete execution completes even on rows for which
                // the bounded oracle reports a cutoff rather than a program trap.
                Assert.Equal(new IrU8Literal((byte)row), new IrTestInterpreter(new IrProgram([function])).Invoke(new IrFunctionId(0, IrType.U8), [new IrU8Literal((byte)row)]));

                foreach (IrSmtFunctionEncoder.Outcome outcome in encodings)
                {
                    BoolExpr agreement = context.MkAnd(context.MkEq(outcome.BoundExceeded, context.MkBool(cutoff)),
                        context.MkEq(outcome.Returned, context.MkBool(!cutoff)), context.MkEq(outcome.Value.Trap, context.MkInt(cutoff ? 3 : 0)),
                        cutoff ? context.MkTrue() : context.MkEq(outcome.Value.Result, context.MkBV(row, 8)));

                    BoolExpr[] premise = [.. inputs.Assumptions, context.MkEq(parameter, context.MkBV(row, 8))];
                    checks.Compare(context, [.. premise, agreement], true, $"seed={seed} cutoff row={row} feasibility");
                    checks.Compare(context, [.. premise, context.MkNot(agreement)], false, $"seed={seed} cutoff row={row} disagreement");
                }
            }
        }

        Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded, IrSmtVerifier.CheckBoundedEquivalent(before, once, bound).Status);
        Assert.Equal(IrSmtVerifier.BoundedStatus.BoundExceeded, IrSmtVerifier.CheckBoundedEquivalent(before, twice, bound).Status);
    }

    private static void EffectsAndTraps(int seed, int family, VerifierFuzzChecks checks)
    {
        uint argument = (uint)new Random(unchecked((seed * 31) + family)).Next(1, 16);
        IrFunctionId mark = new IrFunctionId(1, IrType.U32);
        IrFunctionId failA = new IrFunctionId(2, IrType.U32);
        IrFunctionId failB = new IrFunctionId(3, IrType.U32);
        IrFunctionId root = new IrFunctionId(0, IrType.U32);
        IrVariableId flag = new IrVariableId(0, IrType.Bool);
        IrVariableId scratch = new IrVariableId(1, IrType.U32);

        IrProgram Program(bool mutant)
        {
            IrExpression terminal = family switch
            {
                0 => mutant ? Divide(U32(1), U32(0)) : Index(new IrNullLiteral(IrType.ArrayOf(IrType.U32)), I32(0)),
                2 => Call(mutant ? failB : failA, U32(argument)),
                _ => U32(0)
            };

            List<IrStatement> active = [];
            if (family == 1 && mutant)
                active.Add(Assign(scratch, Call(mark, U32(argument + 1))));

            active.Add(Return(terminal));
            IrFunction function = new IrFunction("SemanticOracle", IrType.U32, [new IrVariable("flag", IrType.Bool)], [new IrVariable("scratch", IrType.U32)],
                Block(Assign(scratch, Call(mark, U32(argument))), new IrIfStatement(Read(flag), new IrBlock(active.ToArray())), Return(U32(0))));

            return new IrProgram([
                function, new IrExternalFunction("Mark", new IrFunctionSignature(IrType.U32, [IrType.U32])),
                new IrExternalFunction("FailA", new IrFunctionSignature(IrType.U32, [IrType.U32])), new IrExternalFunction("FailB", new IrFunctionSignature(IrType.U32, [IrType.U32]))
            ]);
        }

        IrProgram original = Program(false);
        IrProgram mutant = Program(true);
        IrProgram once = IrOptimizer.Optimize(original);
        IrProgram twice = IrOptimizer.Optimize(once);
        IrProgram[] versions = [original, once, twice, mutant];
        IrOptimizerOptions options = new IrOptimizerOptions { FunctionEffects = id => id == mark ? IrFunctionEffects.None : IrFunctionEffects.Pure };
        using Context context = new Context();
        IrSmtEncoder inputs = new IrSmtEncoder(context, program: original);
        IrSmtExternalModel externals = new IrSmtExternalModel(context, inputs, original, options);
        IrSmtFunctionEncoder.Outcome[][] encoded = versions.Select(program => new[]
        {
            new IrSmtFunctionEncoder(context, inputs, program, externalModel: externals).Encode(program.Resolve(root)),
            new IrSmtBoundedEncoder(context, inputs, 3, program, externals).Encode(program.Resolve(root))
        }).ToArray();

        for (int environment = 0; environment < 3; environment++)
        {
            foreach (bool active in new[] { false, true })
            {
                for (int version = 0; version < versions.Length; version++)
                {
                    bool changed = version == 3;
                    int trap = (active, family) switch { (true, 0) => changed ? 2 : 1, (true, 2) => changed ? 6 : 5, _ => 0 };
                    List<uint> observed = [];

                    IrLiteral Handler(IrFunctionId id, IrExternalFunction _, IReadOnlyList<IrLiteral> arguments)
                    {
                        if (id == failA)
                            throw new InvalidOperationException("oracle A");

                        if (id == failB)
                            throw new ArgumentException("oracle B", nameof(arguments));

                        uint value = ((IrU32Literal)arguments[0]).Value;
                        observed.Add(value);
                        return U32(value + (uint)environment);
                    }

                    int actualTrap = 0;

                    try { Assert.Equal(U32(0), new IrTestInterpreter(versions[version]).Invoke(root, [Bool(active)], slotHandler: Handler)); }
                    catch (DivideByZeroException) { actualTrap = 2; }
                    catch (IrExecutionException) { actualTrap = 1; }
                    catch (ArgumentException) { actualTrap = 6; }
                    catch (InvalidOperationException) { actualTrap = 5; }

                    Assert.Equal(trap, actualTrap);
                    Assert.Equal(active && family == 1 && changed ? new[] { argument, argument + 1 } : new[] { argument }, observed);
                    IrSmtExternalModel.State history = externals.CreateState();
                    List<BoolExpr> observations = [context.MkEq(inputs.Encode(Read(flag)).Result, context.MkBool(active))];

                    void Observe(IrFunctionId id, uint value, int completion)
                    {
                        IrSmtEncoder.Value call = externals.Invoke(id, [context.MkBV(value, 32)], context.MkTrue(), history);
                        observations.Add(context.MkEq(call.Trap, context.MkInt(completion)));
                        if (completion == 0)
                            observations.Add(context.MkEq(call.Result, context.MkBV(value + (uint)environment, 32)));
                    }

                    Observe(mark, argument, 0);
                    if (active && family == 1 && changed)
                        Observe(mark, argument + 1, 0);

                    if (active && family == 2)
                        Observe(changed ? failB : failA, argument, trap);

                    foreach (IrSmtFunctionEncoder.Outcome outcome in encoded[version])
                    {
                        BoolExpr match = context.MkAnd(context.MkEq(outcome.Value.Trap, context.MkInt(trap)), context.MkEq(outcome.Returned, context.MkBool(trap == 0)),
                            context.MkNot(outcome.BoundExceeded), context.MkEq(outcome.Effects, history.Trace), trap == 0 ? context.MkEq(outcome.Value.Result, context.MkBV(0, 32)) : context.MkTrue());

                        BoolExpr[] premises = inputs.Assumptions.Concat(observations).Select(expression => (BoolExpr)expression.Simplify()).Where(expression => !expression.IsTrue).Distinct().ToArray();
                        match = (BoolExpr)match.Simplify();
                        string identity = $"seed={seed}, semantic family={family}, version={version}, environment={environment}, active={active}";
                        checks.Compare(context, [.. premises, match], true, identity + " feasibility");
                        checks.Compare(context, [.. premises, context.MkNot(match)], false, identity + " disagreement");
                    }
                }
            }
        }

        Assert.Equal(Status.UNSATISFIABLE, IrSmtVerifier.CheckEquivalent(original.Resolve(root), once.Resolve(root), original, once, options).Status);
        Assert.Equal(Status.UNSATISFIABLE, IrSmtVerifier.CheckEquivalent(original.Resolve(root), twice.Resolve(root), original, twice, options).Status);
        Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(original.Resolve(root), mutant.Resolve(root), original, mutant, options).Status);
    }
}