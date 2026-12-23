using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrSmtTraversal;

public sealed class IrSmtVerifierFuzzTests
{
    // Manual diagnostics can replay a selected program without changing the
    // theory's complete ten-program campaign or dropping any per-program rows.
    internal static void RunPrograms(int seed, int[] programs)
    {
        VerifierFuzzChecks checks = new VerifierFuzzChecks();
        IrFuzzTransformCoverage.Run(seed);
        IrSmtFuzzArithmetic.Run(seed, checks);
        IrSmtSemanticFuzzCases.Run(seed, checks);
        int satisfiable = 0;
        int unsatisfiable = 0;
        int rows = 0;
        int fourthBooleanDrivers = 0;
        int nonlinearLoopDrivers = 0;

        foreach (int index in programs)
        {
            string identity = $"IR verifier fuzz seed={seed}, program={index}";
            VerifierFuzzChecks.Trace(identity + ": constructing program and concrete oracle");
            IrFunction? before = null;

            try
            {
                bool wide = index < 8 && index % 4 == 0;
                before = IrSmtFuzzProgram.Generate(new Random(unchecked((seed * 1000003) + index)), index, wide);
                IrFunction once = IrOptimizer.Optimize(before);
                IrFunction twice = IrOptimizer.Optimize(once);
                IrFunction constant = new IrFunction("Constant", IrType.U32, before.Parameters, [], IrFactory.Block(IrFactory.Return(IrFactory.U32((uint)(index % 3)))));
                IrFunction[] versions =
                [
                    before, once, twice, IrSmtFuzzProgram.Perturb(before), constant,
                    .. index == 9 ? new[] { IrSmtFuzzProgram.PruneRangeBranch(before) } : Array.Empty<IrFunction>()
                ];

                int[] cases = Enumerable.Range(0, 16).SelectMany(flags => Enumerable.Range(0, wide ? 4 : 256).Select(value => (flags << 8) | value)).ToArray();
                IrSmtFuzzProgram.Result[][] truth = versions.Select(function => cases
                                                                                .Select(row => IrSmtFuzzProgram.Evaluate(function, row)).ToArray()).ToArray();

                using Context context = new Context();
                IrSmtEncoder inputs = new IrSmtEncoder(context);
                Expr[] parameters = before.Parameters.Select((parameter, variable) => inputs.Encode(IrFactory.Read(new IrVariableId(variable, parameter.Type))).Result).ToArray();
                if (wide)
                    inputs.Assumptions.Add(context.MkBVULE((BitVecExpr)parameters[0], context.MkBV(3, 32)));

                Dictionary<Expr, Expr> definitions = new Dictionary<Expr, Expr>();
                IrSmtFunctionEncoder.Outcome[] raw = new IrSmtFunctionEncoder.Outcome[versions.Length];
                IrSmtFunctionEncoder.Outcome[] improved = new IrSmtFunctionEncoder.Outcome[versions.Length];

                // Outcome checks retain each encoder's own assertions. Unrelated
                // versions' SSA equations remain in the aggregate pair checks below.
                BoolExpr[] inputAssumptions = inputs.Assumptions.ToArray();
                BoolExpr[][] rawAssumptions = new BoolExpr[versions.Length][];
                BoolExpr[][] improvedAssumptions = new BoolExpr[versions.Length][];

                for (int version = 0; version < versions.Length; version++)
                {
                    IrFunction function = versions[version];
                    int start = inputs.Assumptions.Count;
                    raw[version] = new IrSmtFunctionEncoder(context, inputs, maxLoopIterations: ContainsLoop(function.Body) ? IrSmtFuzzProgram.Bound : null, definitions: definitions).Encode(function);
                    rawAssumptions[version] = [.. inputAssumptions, .. inputs.Assumptions.Skip(start)];
                    start = inputs.Assumptions.Count;
                    improved[version] = new IrSmtBoundedEncoder(context, inputs, IrSmtFuzzProgram.Bound, state: new IrSmtBoundedState(definitions)).Encode(function);
                    improvedAssumptions[version] = [.. inputAssumptions, .. inputs.Assumptions.Skip(start)];
                }

                Expr[] keys = definitions.Keys.ToArray();
                Expr[] values = new Expr[keys.Length];

                for (int variable = 0; variable < keys.Length; variable++)
                {
                    Assert.DoesNotContain(keys[variable], parameters);
                    values[variable] = definitions[keys[variable]].Substitute(keys[..variable], values[..variable]);
                }

                Expr Expand(Expr expression) => expression.Substitute(keys, values).Simplify();
                BoolExpr[] assumptions = inputs.Assumptions.Select(expression => (BoolExpr)Expand(expression)).Where(expression => !expression.IsTrue).ToArray();
                Expr[] bytes = Enumerable.Range(0, wide ? 4 : 256).Select(value => (Expr)context.MkBV((uint)value, wide ? 32U : 8U)).ToArray();
                Expr[] booleans = [context.MkFalse(), context.MkTrue()];
                IrSmtWitnessChecks membership = new IrSmtWitnessChecks(context, parameters);

                for (int version = 0; version < versions.Length; version++)
                {
                    IrTestInterpreter interpreter = new IrTestInterpreter(new IrProgram([versions[version]]));
                    Expr[] original = Observables(raw[version]).Select(Expand).ToArray();
                    Expr[] reduced = Observables(improved[version]).Select(Expand).ToArray();

                    for (int input = 0; input < cases.Length; input++)
                    {
                        int row = cases[input];
                        IrLiteral[] arguments = IrSmtFuzzProgram.Arguments(row, wide);
                        Expr[] literals = [bytes[row & 255], booleans[(row >> 8) & 1], booleans[(row >> 9) & 1], booleans[(row >> 10) & 1], booleans[(row >> 11) & 1]];
                        IrSmtFuzzProgram.Result expected = truth[version][input];

                        try
                        {
                            IrSmtFuzzProgram.Result executed;

                            try
                            {
                                executed = new IrSmtFuzzProgram.Result(((IrU32Literal)interpreter.Invoke(new IrFunctionId(0, IrType.U32), arguments)).Value, 0, true);
                            }
                            catch (IrExecutionException) { executed = new IrSmtFuzzProgram.Result(0, 1, false); }
                            catch (DivideByZeroException) { executed = new IrSmtFuzzProgram.Result(0, 2, false); }

                            Assert.Equal(expected, executed);

                            // A concrete assignment to every recorded SSA definition must
                            // satisfy ALL assertions. This constructs a model for each input,
                            // rather than assuming that UNSAT disagreement is nonvacuous.
                            foreach (BoolExpr assumption in assumptions)
                            {
                                Expr bound = assumption.Substitute(parameters, literals).Simplify();
                                Assert.True(bound.IsTrue, "Base assertion is not satisfied by the constructed valuation: " + bound);
                            }

                            CheckRow(original, expected, parameters, literals);
                            CheckRow(reduced, expected, parameters, literals);
                        }
                        catch (Exception exception)
                        {
                            throw new InvalidOperationException($"{identity}, version={version}, row={row}\n{IrOptimizerSnapshotFormatter.Format(versions[version])}", exception);
                        }

                        rows++;
                    }

                    foreach (int input in new[] { Array.FindIndex(truth[version], outcome => outcome.Returned), Array.FindIndex(truth[version], outcome => outcome.Trap != 0) }.Where(input => input >= 0))
                    {
                        int row = cases[input];
                        BoolExpr[] bindings = parameters.Zip(IrSmtFuzzProgram.Arguments(row, wide).Select(argument => inputs.Encode(argument).Result), context.MkEq).ToArray();
                        IrSmtFuzzProgram.Result expected = truth[version][input];
                        BoolExpr disagreement = context.MkOr(context.MkNot(context.MkEq(improved[version].Value.Trap, context.MkInt(expected.Trap))),
                            context.MkNot(context.MkEq(improved[version].Returned, context.MkBool(expected.Returned))), improved[version].BoundExceeded,
                            expected.Returned ? context.MkNot(context.MkEq(improved[version].Value.Result, context.MkBV(expected.Value, 32))) : context.MkFalse());

                        checks.Compare(context, [.. inputs.Assumptions, .. bindings, disagreement], false, identity + $", version={version}, observation row={row}", definitions);
                        checks.Compare(context, [.. inputs.Assumptions, .. bindings, context.MkNot(disagreement)], true, identity + $", version={version}, model row={row}", definitions);
                    }

                    CheckOutcomeWitnesses(context, parameters, cases, wide, truth[version], raw[version], rawAssumptions[version], definitions, identity + $", version={version}, raw outcomes");
                    CheckOutcomeWitnesses(context, parameters, cases, wide, truth[version], improved[version], improvedAssumptions[version], definitions, identity + $", version={version}, bounded outcomes");
                }

                for (int version = 0; version < versions.Length; version++)
                {
                    bool different = truth[0].Where((outcome, row) => outcome != truth[version][row]).Any();
                    if (different)
                        satisfiable++;
                    else
                        unsatisfiable++;

                    string label = identity + $", version={version}";
                    checks.Compare(context, [.. inputs.Assumptions, Difference(context, raw[0], raw[version])], different, label + ", original encoder");
                    checks.Compare(context, [.. inputs.Assumptions, Difference(context, improved[0], improved[version])], different, label + ", bounded encoder", definitions);
                    IrSmtWitnessChecks.Row[] members = cases.Select((row, input) => new IrSmtWitnessChecks.Row(
                        [bytes[row & 255], booleans[(row >> 8) & 1], booleans[(row >> 9) & 1], booleans[(row >> 10) & 1], booleans[(row >> 11) & 1]],
                        truth[0][input] != truth[version][input])).ToArray();

                    membership.Compare([.. inputs.Assumptions, Difference(context, raw[0], raw[version])], members, label + ", original witness set", definitions);
                    membership.Compare([.. inputs.Assumptions, Difference(context, improved[0], improved[version])], members, label + ", bounded witness set", definitions);

                    // The public drivers quantify over the entire declared type. Only
                    // byte cases have that complete domain here; wide cases instead
                    // test the original/reduced queries under their explicit x <= 3 premise.
                    if (wide)
                        continue;

                    if (ContainsLoop(before.Body))
                    {
                        bool deepRefinement = false;
                        IrSmtVerifier.BoundedResult result = IrSmtVerifier.CheckBoundedEquivalent(before, versions[version], IrSmtFuzzProgram.Bound,
                            observeArithmetic: index == 9 && version == 5 ? observation => deepRefinement |= observation.DeepProducts > 0 && observation.Refinements > 0 && observation.Status == Status.UNSATISFIABLE : null,
                            useOptimizedEncoding: !(index == 9 && version == 5), products: index == 9 && version == 5 ? IrSmtProducts.Congruent : IrSmtProducts.Automatic);

                        Assert.True(result.Status == (different ? IrSmtVerifier.BoundedStatus.Counterexample : IrSmtVerifier.BoundedStatus.EquivalentWithinBound), label + "\n" + result.Diagnostic);
                        if (index == 9 && version is 1 or 2 or 3)
                            nonlinearLoopDrivers++;

                        if (index == 9 && version == 5)
                            Assert.True(deepRefinement, "The bounded driver did not complete arithmetic refinement with a live deep product.");
                    }
                    else
                    {
                        IrSmtVerifier.Result result = IrSmtVerifier.CheckEquivalent(before, versions[version]);
                        Assert.True(result.Status == (different ? Status.SATISFIABLE : Status.UNSATISFIABLE), label + "\n" + result.Diagnostic);
                    }

                    if (index >= 8 && version == 3)
                    {
                        Assert.True(cases.Where((_, input) => truth[0][input] != truth[3][input]).Any(row => (row & 2048) != 0));

                        IrFunction Pin(IrFunction function) => new IrFunction(function.Name, function.ReturnType, function.Parameters, function.Locals,
                            IrFactory.Block([IrFactory.Assign(new IrVariableId(4, IrType.Bool), IrFactory.Bool(false)), .. function.Body.Statements]));

                        if (index == 9)
                            IrSmtVerifier.AssertBoundedEquivalent(Pin(before), Pin(versions[3]), IrSmtFuzzProgram.Bound);
                        else
                            IrSmtVerifier.AssertEquivalent(Pin(before), Pin(versions[3]));

                        fourthBooleanDrivers++;
                    }
                }
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"Fuzz case seed={seed}, program={index}\n{(before == null ? "<construction incomplete>" : IrOptimizerSnapshotFormatter.Format(before))}", exception);
            }
        }

        Assert.True(satisfiable > 0 && unsatisfiable > 0, "The generated campaign must exercise both counterexamples and proofs.");
        Assert.Equal(programs.Count(index => index is 8 or 9), fourthBooleanDrivers);
        Assert.Equal(programs.Contains(9) ? 3 : 0, nonlinearLoopDrivers);
        checks.RequireCoverage(arithmetic: true);
        TestContext.Current.TestOutputHelper?.WriteLine($"Verifier IR fuzz seed={seed}, programs=[{string.Join(',', programs)}]: {rows} exhaustive input/version rows; {satisfiable} differing and {unsatisfiable} equivalent program pairs. Four Boolean inputs are fully enumerated, including the input beyond the driver's three-case-split limit. {checks.Summary}");
    }

    [Theory]
    [InlineData(19)]
    [InlineData(47)]
    [InlineData(97)]
    public void Verify_EnumeratedHistoriesAndCompletions_AgreesWithQueryEncodings(int seed)
    {
        VerifierFuzzChecks checks = new VerifierFuzzChecks();
        int rows = 0;
        for (int index = 0; index < 24; index++)
            rows += IrSmtFuzzQuery.Run(seed, index, checks);

        checks.RequireCoverage(arithmetic: false);
        TestContext.Current.TestOutputHelper?.WriteLine($"Verifier formula fuzz seed={seed}: {rows} exhaustive input/environment rows. {checks.Summary}");
    }

    [Theory]
    [InlineData(17)]
    [InlineData(43)]
    [InlineData(91)]
    public void Verify_EnumeratedPrograms_AgreesWithOriginalAndImprovedVerification(int seed) => RunPrograms(seed, Enumerable.Range(0, 10).ToArray());

    private static void CheckOutcomeWitnesses(Context context, Expr[] parameters, int[] cases, bool wide, IrSmtFuzzProgram.Result[] truth,
                                              IrSmtFunctionEncoder.Outcome outcome, BoolExpr[] assumptions, IReadOnlyDictionary<Expr, Expr> definitions, string identity)
    {
        BitVecExpr trap = (BitVecExpr)context.MkFreshConst("expectedTrap", context.MkBitVecSort(2));
        BoolExpr returned = (BoolExpr)context.MkFreshConst("expectedReturn", context.BoolSort);
        BitVecExpr value = (BitVecExpr)context.MkFreshConst("expectedValue", context.MkBitVecSort(32));
        BoolExpr match = (BoolExpr)context.MkFreshConst("expectMatch", context.BoolSort);
        Expr trapCode = context.MkITE(context.MkEq(trap, context.MkBV(0, 2)), context.MkInt(0),
            context.MkITE(context.MkEq(trap, context.MkBV(1, 2)), context.MkInt(1), context.MkInt(2)));

        BoolExpr different = context.MkOr(outcome.BoundExceeded, context.MkNot(context.MkEq(outcome.Value.Trap, trapCode)),
            context.MkNot(context.MkEq(outcome.Returned, returned)), context.MkNot(context.MkEq(outcome.Effects, context.MkInt(0))),
            context.MkAnd(returned, outcome.Returned, context.MkNot(context.MkEq(outcome.Value.Result, value))));

        List<IrSmtWitnessChecks.Row> rows = new List<IrSmtWitnessChecks.Row>();

        for (int input = 0; input < cases.Length; input++)
        {
            IrSmtFuzzProgram.Result expected = truth[input];
            Expr[] values =
            [
                .. IrSmtFuzzProgram.Arguments(cases[input], wide).Select(argument => argument switch
                {
                    IrU8Literal number => (Expr)context.MkBV(number.Value, 8), IrU32Literal number => context.MkBV(number.Value, 32), IrBoolLiteral boolean => context.MkBool(boolean.Value), _ => throw new InvalidOperationException("Unknown enumerated input.")
                }),
                context.MkBV((uint)expected.Trap, 2), context.MkBool(expected.Returned), context.MkBV(expected.Value, 32)
            ];

            rows.Add(new IrSmtWitnessChecks.Row([.. values, context.MkFalse()], false));
            rows.Add(new IrSmtWitnessChecks.Row([.. values, context.MkTrue()], true));
        }

        new IrSmtWitnessChecks(context, [.. parameters, trap, returned, value, match]).Compare(
            [.. assumptions, context.MkBVULE(trap, context.MkBV(2, 2)), context.MkXor(match, different)], rows, identity, definitions);
    }

    private static Expr[] Observables(IrSmtFunctionEncoder.Outcome outcome) => [outcome.Value.Trap, outcome.Returned, outcome.BoundExceeded, outcome.Effects, outcome.Value.Result];

    private static void CheckRow(Expr[] outcome, IrSmtFuzzProgram.Result expected, Expr[] parameters, Expr[] literals)
    {
        Expr[] evaluated = outcome.Select(expression => expression.Substitute(parameters, literals).Simplify()).ToArray();
        Assert.Equal(expected.Trap, Assert.IsType<IntNum>(evaluated[0]).Int);
        Assert.True(expected.Returned ? evaluated[1].IsTrue : evaluated[1].IsFalse);
        Assert.True(evaluated[2].IsFalse);
        Assert.Equal(0, Assert.IsType<IntNum>(evaluated[3]).Int);
        if (expected.Returned)
            Assert.Equal(expected.Value, Assert.IsType<BitVecNum>(evaluated[4]).UInt64);
    }

    private static BoolExpr Difference(Context context, IrSmtFunctionEncoder.Outcome a, IrSmtFunctionEncoder.Outcome b) => context.MkOr(
        a.BoundExceeded, b.BoundExceeded, context.MkNot(context.MkEq(a.Value.Trap, b.Value.Trap)), context.MkNot(context.MkEq(a.Returned, b.Returned)),
        context.MkNot(context.MkEq(a.Effects, b.Effects)), context.MkAnd(a.Returned, b.Returned, context.MkNot(context.MkEq(a.Value.Result, b.Value.Result))));
}