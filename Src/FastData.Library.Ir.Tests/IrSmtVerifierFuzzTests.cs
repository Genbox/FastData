using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrSmtTraversal;

// All native objects belong to the explicitly disposed per-program context.
#pragma warning disable IDISP001, IDISP003, IDISP004

public sealed class IrSmtVerifierFuzzTests
{
    [Theory]
    [InlineData(17)]
    [InlineData(43)]
    [InlineData(91)]
    public void EnumeratedProgramsAgreeWithOriginalAndImprovedVerification(int seed) => RunPrograms(seed, Enumerable.Range(0, 10).ToArray());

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
                IrFunction[] versions = [before, once, twice, IrSmtFuzzProgram.Perturb(before), constant,
                    .. index == 9 ? new[] { IrSmtFuzzProgram.PruneRangeBranch(before) } : Array.Empty<IrFunction>()];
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
                    if (different) satisfiable++;
                    else unsatisfiable++;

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
    public void EnumeratedHistoriesAndCompletionsAgreeWithQueryEncodings(int seed)
    {
        VerifierFuzzChecks checks = new VerifierFuzzChecks();
        int rows = 0;
        for (int index = 0; index < 24; index++)
            rows += IrSmtFuzzQuery.Run(seed, index, checks);

        checks.RequireCoverage(arithmetic: false);
        TestContext.Current.TestOutputHelper?.WriteLine($"Verifier formula fuzz seed={seed}: {rows} exhaustive input/environment rows. {checks.Summary}");
    }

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
            Expr[] values = [.. IrSmtFuzzProgram.Arguments(cases[input], wide).Select(argument => argument switch
                { IrU8Literal number => (Expr)context.MkBV(number.Value, 8), IrU32Literal number => context.MkBV(number.Value, 32), IrBoolLiteral boolean => context.MkBool(boolean.Value), _ => throw new InvalidOperationException("Unknown enumerated input.") }),
                context.MkBV((uint)expected.Trap, 2), context.MkBool(expected.Returned), context.MkBV(expected.Value, 32)];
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

internal sealed class VerifierFuzzChecks
{
    private static readonly bool _trace = Environment.GetEnvironmentVariable("FASTDATA_IR_SMT_TRACE") == "1";

    internal static void Trace(string message)
    {
        if (_trace)
            Console.WriteLine($"{DateTime.UtcNow:O} {message}");
    }

    private int _queries;
    private int _spurious;
    private int _shared;
    private int _congruent;
    private int _refinements;
    private int _refinementProofs;
    private int _sharedOperations;
    private int _congruentOperations;
    private int _products;
    private int _deepProductProofs;
    private uint _maximumWidth;
    private int _productDegree;
    private int _congruenceRejections;
    private int _satisfiable;
    private int _unsatisfiable;
    private int _divisionRecoveries;

    internal string Summary => $"{_queries} original/finite/refined comparisons; {Processed.Proofs} preprocessed proofs and {Processed.Witnesses} preprocessed satisfiable queries; SSA strategy: {Ssa.Proofs} proofs, {Ssa.Witnesses} satisfiable queries, {Ssa.Unknown} inconclusive attempts (not proofs); isolated recovery: {Isolated.Proofs} proofs, {Isolated.Unknown} unresolved proof attempts (not proofs); {_shared} completed shared-value queries ({_sharedOperations} applications), {_congruent} completed congruent-function queries ({_congruentOperations} applications, {_products} products, {_deepProductProofs} deep-product proofs, maximum width {_maximumWidth}, product degree up to {_productDegree}, saturated at 33); {_refinements} arithmetic refinements, {_refinementProofs} coarse-SAT-to-UNSAT refinement proofs; {_spurious} coarse spurious SAT results (not proofs); {_divisionRecoveries} solver timeouts recovered with solver-proved division bounds; no unknown final results.";

    private enum Expectation { Exact, Coarse, OptionalExact, ProofOnly }
    private sealed record Strategy(string Name, IrSmtPreprocessing Preprocessing, IrSmtRefinement Refinement, Expectation Expectation)
    {
        internal int Proofs;
        internal int Witnesses;
        internal int Unknown;
        internal void Record(Status status)
        {
            if (status == Status.UNKNOWN) Unknown++;
            else if (status == Status.UNSATISFIABLE) Proofs++;
            else Witnesses++;
        }
    }
    private readonly Strategy[] _strategies =
    [
        new Strategy("SSA preprocessing", IrSmtPreprocessing.Ssa, IrSmtRefinement.Exact, Expectation.OptionalExact),
        new Strategy("preprocessed coarse abstraction", IrSmtPreprocessing.Aig, IrSmtRefinement.Coarse, Expectation.Coarse),
        new Strategy("preprocessed refined abstraction", IrSmtPreprocessing.Aig, IrSmtRefinement.Exact, Expectation.Exact),
        new Strategy("isolated recovery", IrSmtPreprocessing.None, IrSmtRefinement.Exact, Expectation.ProofOnly),
        new Strategy("coarse abstraction", IrSmtPreprocessing.None, IrSmtRefinement.Coarse, Expectation.Coarse),
        new Strategy("refined abstraction", IrSmtPreprocessing.None, IrSmtRefinement.Exact, Expectation.Exact)
    ];

    private Strategy Ssa => _strategies.Single(strategy => strategy.Preprocessing == IrSmtPreprocessing.Ssa);
    private Strategy Processed => _strategies.Single(strategy => strategy.Preprocessing == IrSmtPreprocessing.Aig && strategy.Expectation == Expectation.Exact);
    private Strategy Isolated => _strategies.Single(strategy => strategy.Expectation == Expectation.ProofOnly);

    internal void RequireCoverage(bool arithmetic)
    {
        Assert.True(_satisfiable > 0 && _unsatisfiable > 0);
        Assert.True(Processed.Proofs > 0 && Processed.Witnesses > 0);
        Assert.True(Ssa.Proofs > 0 && Ssa.Witnesses > 0);
        Assert.True(Isolated.Proofs > 0);
        Assert.True(_queries > 0);
        if (arithmetic)
        {
            Assert.True(_shared > 0 && _sharedOperations > 0, "No completed query actually used shared arithmetic values. " + Summary);
            Assert.True(_congruent > 0 && _products > 0 && _deepProductProofs > 0 && _maximumWidth > 16 && _productDegree > 32,
                "No completed proof actually abstracted a deep product. " + Summary);
            Assert.True(_refinementProofs > 0, "No coarse SAT model was refuted by arithmetic refinement to UNSAT. " + Summary);
        }
        else
            Assert.True(_congruenceRejections > 0, "No otherwise valid same-key/different-completion row required function congruence.");
    }

    internal void RecordCongruenceRejections(int rows) => _congruenceRejections += rows;

    internal void Compare(Context context, BoolExpr[] assertions, bool satisfiable, string identity, IReadOnlyDictionary<Expr, Expr>? definitions = null)
    {
        BoolExpr[]? finite = null;
        BoolExpr[] originalProblem = assertions;
        BoolExpr[]? finiteProblem = null;
        BoolExpr[]? accelerated = null;
        List<(uint Width, BoolExpr Query, Status Status)> divisionProofs = new List<(uint, BoolExpr, Status)>();
        string phase = "original encoding";
        Trace(identity + ": " + phase);
        string? acceleratedStrategy = null;
        Status actual = Status.UNKNOWN;
        try
        {
            Status expected = satisfiable ? Status.SATISFIABLE : Status.UNSATISFIABLE;
            using Solver original = IrSmtSolver.Create(context);
            using Solver reduced = IrSmtSolver.Create(context, tactic: "qfbv");
            BoolExpr[] CheckExact(Solver solver, BoolExpr[] problem, string label)
            {
                actual = solver.Check();
                if (actual != Status.UNKNOWN)
                    return problem;

                phase = label + ": proving unsigned-division solver hints";
                Trace(identity + ": solver inconclusive; " + phase);
                BoolExpr[] hints = IrSmtDivisionBounds.Prove(context, problem, (width, query, status) => divisionProofs.Add((width, query, status)));
                if (hints.Length > 0)
                {
                    // Retain every translated assertion. These extra instances
                    // come from independently proved universal BV theorems.
                    problem = [.. problem, .. hints];
                    phase = label + " with proved unsigned-division bounds";
                    Trace(identity + ": " + phase);
                    solver.Reset();
                    IrSmtSolver.Configure(context, solver);
                    solver.Assert(problem);
                    actual = solver.Check();
                    if (actual != Status.UNKNOWN)
                        _divisionRecoveries++;
                }
                return problem;
            }

            original.Assert(assertions);
            originalProblem = CheckExact(original, assertions, "original encoding");
            Assert.Equal(expected, actual);
            phase = "finite encoding";
            Trace(identity + ": " + phase);
            actual = Status.UNKNOWN;
            finite = new IrSmtFiniteQuery(context).Encode(assertions);
            reduced.Assert(finite);
            finiteProblem = CheckExact(reduced, finite, "finite encoding");
            Assert.Equal(expected, actual);
            IrSmtQueryAbstraction.Observation? last = null;
            bool coarseSat = false;
            void Capture(IrSmtQueryAbstraction.Observation observation, BoolExpr[] problem)
            {
                accelerated = problem;
                acceleratedStrategy = observation.Congruent ? null : "qfbv";
                last = observation;
                coarseSat |= observation.Status == Status.SATISFIABLE && observation.Refinements == 0;
            }
            (Status Status, int Refinements) Attempt(Func<(Status Status, int Refinements)> check, bool exact = true)
            {
                actual = Status.UNKNOWN;
                accelerated = null;
                last = null;
                coarseSat = false;
                (Status status, int refinements) = check();
                _refinements += refinements;
                if (exact && status != Status.UNKNOWN && last is { Operations: > 0 } observation)
                {
                    if (observation.Congruent)
                    {
                        _congruent++;
                        _congruentOperations += observation.Operations;
                    }
                    else
                    {
                        _shared++;
                        _sharedOperations += observation.Operations;
                    }
                    _products += observation.Products;
                    _maximumWidth = Math.Max(_maximumWidth, observation.MaximumWidth);
                    _productDegree = Math.Max(_productDegree, observation.ProductDegree);
                    if (status == Status.UNSATISFIABLE && observation.DeepProducts > 0)
                        _deepProductProofs++;

                    if (status == Status.UNSATISFIABLE && coarseSat && refinements > 0)
                        _refinementProofs++;
                }
                return (status, refinements);
            }
            foreach (Strategy strategy in _strategies)
            {
                phase = strategy.Name;
                Trace(identity + ": " + phase);
                actual = Status.UNKNOWN;
                accelerated = null;
                bool proofOnly = strategy.Expectation == Expectation.ProofOnly;
                bool coarse = strategy.Expectation == Expectation.Coarse;
                if (proofOnly)
                    actual = IrSmtQueryAbstraction.TryProvePreprocessed(context, assertions, IrSmtSolver.TimeoutMilliseconds) ? Status.UNSATISFIABLE : Status.UNKNOWN;
                else
                    actual = Attempt(() => IrSmtQueryAbstraction.Check(context, assertions, IrSmtSolver.TimeoutMilliseconds, definitions,
                        refinement: strategy.Refinement, observe: Capture,
                        products: strategy.Preprocessing == IrSmtPreprocessing.Ssa ? IrSmtProducts.Congruent : IrSmtProducts.Automatic, preprocessing: strategy.Preprocessing), exact: !coarse).Status;
                if (!proofOnly || !satisfiable)
                    strategy.Record(actual);

                if (proofOnly)
                {
                    Assert.False(satisfiable && actual == Status.UNSATISFIABLE, "An enumerated witness was excluded by isolated recovery.");
                    continue;
                }
                if (strategy.Expectation == Expectation.OptionalExact && actual == Status.UNKNOWN)
                    continue;

                Assert.NotEqual(Status.UNKNOWN, actual);
                if (!coarse || satisfiable)
                    Assert.Equal(expected, actual);
                else if (actual == Status.SATISFIABLE)
                    _spurious++;
            }
            _queries++;
            if (satisfiable) _satisfiable++;
            else _unsatisfiable++;
        }
        catch (Exception exception)
        {
            StringBuilder diagnostic = new StringBuilder("; " + identity).Append('\n');
            void Dump(string name, BoolExpr[]? formula, string? attemptedStrategy = null)
            {
                if (formula == null)
                    return;

                string? tactic = attemptedStrategy ?? name switch
                {
                    "Finite" => "qfbv",
                    _ when name.StartsWith("Accelerated", StringComparison.Ordinal) => acceleratedStrategy,
                    _ => null
                };
                diagnostic.Append("\n; ").Append(name).Append('\n').Append(IrSmtSolver.FormatProblem(context, formula, tactic));
            }
            Dump("Original", assertions);
            if (!ReferenceEquals(originalProblem, assertions))
                Dump("Original recovery", originalProblem);
            if (definitions != null)
                Dump("Exact definition metadata", definitions.Select(pair => context.MkEq(pair.Key, pair.Value)).ToArray());

            Dump("Finite", finite);
            if (finiteProblem != null && !ReferenceEquals(finiteProblem, finite))
                Dump("Finite recovery", finiteProblem, "qfbv");
            foreach ((uint width, BoolExpr query, Status status) in divisionProofs)
                Dump($"Division bound theorem width={width}, status={status}", [query]);
            Dump("Accelerated (last attempted query)", accelerated);
            if (accelerated == null)
                diagnostic.Append("\n; No accelerated solver query: normalization discharged the goal or the fragment was unsupported.\n");
            string path = IrSmtDiagnosticFiles.Write("VerifierFuzzDiagnostics", identity, diagnostic.ToString(), ".smt2");
            string failure = (actual, satisfiable) switch
            {
                (Status.UNKNOWN, _) => "Inconclusive or unsupported query",
                (Status.UNSATISFIABLE, true) => "False proof: a directly enumerated witness was excluded",
                (Status.SATISFIABLE, false) => "SAT disagrees with enumeration; a refined abstraction may still be inconclusive",
                _ => "Verification phase failed after a matching solver result"
            };
            throw new InvalidOperationException($"{identity}: {failure}. Phase={phase}; actual={actual}; enumeration expected {(satisfiable ? "SAT" : "UNSAT")}. Replay: {path}", exception);
        }
    }
}