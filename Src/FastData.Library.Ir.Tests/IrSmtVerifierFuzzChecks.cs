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