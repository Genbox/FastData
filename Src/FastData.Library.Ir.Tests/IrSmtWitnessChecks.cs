using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// Input observations are ground UF applications, not eliminable SSA constants.
// Their values are bound AFTER translating one complete symbolic query. Each
// original row therefore checks membership in that same translated witness set.
#pragma warning disable IDISP001, IDISP003, IDISP004
internal sealed class IrSmtWitnessChecks
{
    private readonly Context _context;
    private readonly Expr[] _inputs;
    private readonly Expr[] _observations;
    private readonly HashSet<FuncDecl> _retained;

    internal IrSmtWitnessChecks(Context context, Expr[] inputs)
    {
        _context = context;
        _inputs = inputs;
        _observations = inputs.Select(input => context.MkFreshFuncDecl("observedInput", [context.MkBitVecSort(1)], input.Sort).Apply(context.MkBV(0, 1))).ToArray();
        _retained = _observations.Select(value => value.FuncDecl).ToHashSet();
    }

    internal readonly record struct Row(Expr[] Values, bool Member);

    internal void Compare(BoolExpr[] assertions, IReadOnlyList<Row> rows, string identity, IReadOnlyDictionary<Expr, Expr>? definitions = null)
    {
        BoolExpr[] source = assertions.Select(assertion => (BoolExpr)assertion.Substitute(_inputs, _observations)).ToArray();
        Dictionary<Expr, Expr>? exact = definitions?.ToDictionary(pair => pair.Key.Substitute(_inputs, _observations), pair => pair.Value.Substitute(_inputs, _observations));
        // Keep the unmodified unbound-query checks too. These additional queries
        // protect observations through the actual finite/SSA/arithmetic rewrites.
        (string Name, Func<BoolExpr[]> Encode)[] versions =
        [
            ("original", () => source),
            ("finite", () => new IrSmtFiniteQuery(_context, _retained).Encode(source)),
            ("arithmetic", () => IrSmtQueryAbstraction.EncodeExact(_context, source, exact, _retained)),
            ("SSA", () => IrSmtQueryAbstraction.EncodeExact(_context, source, exact, _retained, IrSmtPreprocessing.Ssa)),
            ("AIG", () => IrSmtQueryAbstraction.EncodeExact(_context, source, exact, _retained, IrSmtPreprocessing.Aig))
        ];
        using Tactic simplify = _context.MkTactic("simplify");
        using Tactic propagate = _context.MkTactic("propagate-values");
        using Tactic equations = _context.MkTactic("solve-eqs");
        using Tactic fixedRow = _context.Then(simplify, propagate, equations, simplify);
        foreach ((string name, Func<BoolExpr[]> encode) in versions)
        {
            BoolExpr[] formula = encode();
            HashSet<Expr> visited = new HashSet<Expr>();
            Stack<Expr> pending = new Stack<Expr>(formula);
            while (pending.TryPop(out Expr? expression))
            {
                if (!visited.Add(expression) || !expression.IsApp)
                    continue;

                // Fixing one application is equivalent to an input binding only
                // while that fresh observation function is used at this one point.
                if (_retained.Contains(expression.FuncDecl) && !_observations.Contains(expression))
                    Assert.Fail($"{identity}: {name} introduced another application of an input observation: {expression}");

                foreach (Expr child in expression.Args)
                    pending.Push(child);
            }
            VerifierFuzzChecks.Trace(identity + ": witness strategy " + name + $", {rows.Count} rows");
            using Solver solver = IrSmtSolver.Create(_context);
            if (rows.All(row => !row.Member))
            {
                solver.Assert(formula);
                Status global = solver.Check();
                if (global == Status.UNSATISFIABLE)
                    continue;

                // This is only a shortcut. An inconclusive global nonlinear
                // query cannot invalidate the complete finite row proof below.
                // Every row still requires its own conclusive membership result.
                VerifierFuzzChecks.Trace(identity + ": global shortcut " + global + "; checking every enumerated row");
            }

            BoolExpr complete = _context.MkAnd(formula);
            Dictionary<BoolExpr, Status> identicalRows = new Dictionary<BoolExpr, Status>();
            Dictionary<BoolExpr, Status> groundedRows = new Dictionary<BoolExpr, Status>();
            for (int index = 0; index < rows.Count; index++)
            {
                Row row = rows[index];
                // Substitution is AFTER the whole-query translation. Observations
                // are independent fresh function applications used at one fixed
                // argument, so fixing them is exactly the original row binding.
                // Reset lets Z3 fold these constants before bit-blasting, instead
                // of retaining circuits for the entire unbound nonlinear domain.
                BoolExpr bound = (BoolExpr)complete.Substitute(_observations, row.Values).Simplify();
                BoolExpr grounded = bound;
                Status actual;
                if (!groundedRows.TryGetValue(grounded, out actual))
                {
                    // An unused Boolean or an already-trapped path can give
                    // several inputs the exact same whole translated formula.
                    // Reuse only that exact problem's status; every row still
                    // checks its independent expected membership below.
                    if (!bound.IsTrue && !bound.IsFalse)
                    {
                        using Goal goal = _context.MkGoal();
                        goal.Assert(bound);
                        using ApplyResult reduced = fixedRow.Apply(goal);
                        Assert.Single(reduced.Subgoals);
                        bound = (BoolExpr)_context.MkAnd(reduced.Subgoals[0].Formulas).Simplify();
                    }
                    if (bound.IsTrue || bound.IsFalse)
                        actual = bound.IsTrue ? Status.SATISFIABLE : Status.UNSATISFIABLE;
                    else if (identicalRows.TryGetValue(bound, out Status known))
                        actual = known;
                    else
                    {
                        solver.Reset();
                        IrSmtSolver.Configure(_context, solver);
                        solver.Assert(bound);
                        actual = solver.Check();
                        identicalRows.Add(bound, actual);
                    }
                    groundedRows.Add(grounded, actual);
                }
                Status expected = row.Member ? Status.SATISFIABLE : Status.UNSATISFIABLE;
                if (actual != expected)
                    Assert.Fail($"{identity}: {name}, row={index}, inputs=[{string.Join(", ", row.Values.Select(value => value.ToString()))}]; expected={expected}, actual={actual}. Witness membership must agree, not only overall SAT.");
            }
        }
    }
}