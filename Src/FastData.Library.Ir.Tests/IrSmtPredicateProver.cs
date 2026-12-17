using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// Only managed schema results survive the query's disposable native context.
#pragma warning disable IDISP001, IDISP003, IDISP004

internal sealed class IrSmtPredicateProver(Context context)
{
    private static readonly ConcurrentDictionary<string, int> Results = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);

    private const int CacheCapacity = 4096;
    private const int CacheCharacters = 8 * 1024 * 1024;
    private static int _cachedCharacters;
    private static readonly Lock CacheGate = new Lock();

    private static void Remember(string key, int result)
    {
        // Only managed schema results survive a context. Bound retained
        // serialization as well as entries, including under parallel campaigns.
        if (key.Length > 65_536)
            return;

        lock (CacheGate)
        {
            if (Results.TryGetValue(key, out int existing))
            {
                if (existing == 0)
                    Results[key] = result;

                return;
            }

            if (Results.Count >= CacheCapacity || _cachedCharacters + key.Length > CacheCharacters)
            {
                Results.Clear();
                _cachedCharacters = 0;
            }

            Results[key] = result;
            _cachedCharacters += key.Length;
        }
    }

    private readonly Dictionary<Expr, Expr> _reduced = new Dictionary<Expr, Expr>();

    internal BoolExpr Reduce(BoolExpr predicate) => (BoolExpr)Visit(predicate);

    private Expr Visit(Expr expression)
    {
        if (_reduced.TryGetValue(expression, out Expr? existing))
            return existing;

        if (!expression.IsApp || expression.IsConst || expression is BitVecExpr)
            return expression;

        Expr result;
        if (expression is BoolExpr predicate && expression.Args.Length != 0 && expression.Args[0] is BitVecExpr)
            result = ProvePredicate(predicate);
        else
            result = expression.FuncDecl.Apply(expression.Args.Select(Visit).ToArray()).Simplify();

        _reduced.Add(expression, result);
        return result;
    }

    private BoolExpr ProvePredicate(BoolExpr predicate)
    {
        Dictionary<Expr, int> depths = new Dictionary<Expr, int>();
        HashSet<Expr> cuts = new HashSet<Expr>();
        static bool Shell(Expr expression)
        {
            if (!expression.IsApp)
                return false;

            Z3_decl_kind kind = expression.FuncDecl.DeclKind;
            return kind is Z3_decl_kind.Z3_OP_CONCAT or Z3_decl_kind.Z3_OP_EXTRACT or Z3_decl_kind.Z3_OP_ZERO_EXT or Z3_decl_kind.Z3_OP_SIGN_EXT
                   || (kind is Z3_decl_kind.Z3_OP_BAND or Z3_decl_kind.Z3_OP_BOR or Z3_decl_kind.Z3_OP_BLSHR or Z3_decl_kind.Z3_OP_BASHR or Z3_decl_kind.Z3_OP_BSHL or Z3_decl_kind.Z3_OP_BUREM or Z3_decl_kind.Z3_OP_BUREM_I
                   && expression.Args.Any(child => child is BitVecNum));
        }

        void FindCuts(Expr expression, int depth)
        {
            if (expression.IsNumeral)
                return;

            if (depths.TryGetValue(expression, out int seen) && seen <= depth)
                return;

            depths[expression] = depth;
            bool symbolic = expression.IsApp && expression.FuncDecl.DeclKind == Z3_decl_kind.Z3_OP_UNINTERPRETED;
            if (symbolic || expression.IsVar || expression.IsQuantifier || (depth == 0 && !expression.IsConst && !Shell(expression)))
            {
                cuts.Add(expression);
                return;
            }

            if (!expression.IsApp || expression.IsConst)
                return;

            int next = Shell(expression) ? depth : depth - 1;
            foreach (Expr child in expression.Args)
                FindCuts(child, next);
        }
        FindCuts(predicate, 5);

        Dictionary<Expr, Expr> inputs = new Dictionary<Expr, Expr>();
        Dictionary<Expr, Expr> rebuilt = new Dictionary<Expr, Expr>();
        Expr Abstract(Expr expression)
        {
            if (cuts.Contains(expression))
            {
                if (!inputs.TryGetValue(expression, out Expr? value))
                {
                    value = context.MkConst("predicate_input" + inputs.Count, expression.Sort);
                    inputs.Add(expression, value);
                }
                return value;
            }

            if (rebuilt.TryGetValue(expression, out Expr? existing))
                return existing;

            if (!expression.IsApp || expression.IsConst)
                return expression;

            Expr abstracted = expression.FuncDecl.Apply(expression.Args.Select(Abstract).ToArray());
            rebuilt.Add(expression, abstracted);
            return abstracted;
        }

        // Cut the same subexpression at EVERY occurrence, even at different
        // depths. Conversions and literal masks retain their range information.
        // Every cut remains an arbitrary typed value, so this domain contains all
        // original valuations without contracts, definitions or inferred ranges.
        BoolExpr schema = (BoolExpr)Abstract(predicate).Simplify();
        if (schema.IsTrue || schema.IsFalse)
            return schema;

        using Solver problem = context.MkSolver();
        problem.Assert(schema);
        // Declarations (including widths/sorts) are part of the cache key. All
        // symbolic names above are canonical; no context-owned AST is cached.
        string key = problem.ToString();
        if (!Results.TryGetValue(key, out int result))
        {
            result = Prove(schema);
            Remember(key, result);
        }
        return result switch { 1 => context.MkTrue(), -1 => context.MkFalse(), _ => predicate };
    }

    internal bool ImpossiblePath(BoolExpr path, IReadOnlyDictionary<Expr, Expr> definitions)
    {
        Dictionary<Expr, Expr> values = new Dictionary<Expr, Expr>();
        int remaining = 4096;
        Expr Arbitrary(Expr expression)
        {
            if (!values.TryGetValue(expression, out Expr? value))
            {
                value = context.MkConst("path_input" + values.Count, expression.Sort);
                values.Add(expression, value);
            }
            return value;
        }

        Expr Narrow(Expr expression, int depth)
        {
            if (expression.IsNumeral)
                return expression;

            if (expression is BoolExpr boolean)
                return Boolean(boolean, depth);

            if (expression is not BitVecExpr bits || bits.SortSize > 16 || depth == 0 || --remaining < 0)
                return Arbitrary(expression);

            if (definitions.TryGetValue(expression, out Expr? definition))
                return Narrow(definition, depth - 1);

            if (!expression.IsApp || expression.FuncDecl.DeclKind == Z3_decl_kind.Z3_OP_UNINTERPRETED)
                return Arbitrary(expression);

            if (expression.IsConst)
                return expression;

            // Wide operands of extracts become arbitrary wide values. Only the
            // narrow result bits participate, without expanding wide arithmetic.
            return expression.FuncDecl.Apply(expression.Args.Select(child => Narrow(child, depth - 1)).ToArray());
        }

        BoolExpr Boolean(BoolExpr expression, int depth)
        {
            expression = (BoolExpr)expression.Simplify();
            if (expression.IsTrue || expression.IsFalse)
                return expression;

            if (depth == 0 || --remaining < 0)
                return (BoolExpr)Arbitrary(expression);

            if (definitions.TryGetValue(expression, out Expr? definition) && definition is BoolExpr boolean)
                return Boolean(boolean, depth - 1);

            if (!expression.IsApp || expression.IsConst || expression.FuncDecl.DeclKind == Z3_decl_kind.Z3_OP_UNINTERPRETED)
                return (BoolExpr)Arbitrary(expression);

            Expr[] children = expression.Args;
            if (children.All(child => child is BoolExpr))
                return (BoolExpr)expression.FuncDecl.Apply(children.Select(child => Boolean((BoolExpr)child, depth - 1)).ToArray());

            if (children.All(child => child is BitVecExpr bits && bits.SortSize <= 16))
                return (BoolExpr)expression.FuncDecl.Apply(children.Select(child => Narrow(child, depth - 1)).ToArray());

            return (BoolExpr)Arbitrary(expression);
        }

        // Preserve Boolean correlations and narrow arithmetic, but replace wide
        // predicates by independent atoms. UNSAT in this enlarged domain proves
        // the exact path impossible. SAT/UNKNOWN supply no pruning permission.
        BoolExpr schema = (BoolExpr)Boolean(path, 128).Simplify();
        using Solver problem = context.MkSolver();
        problem.Assert(schema);
        string key = problem.ToString();
        if (Results.TryGetValue(key, out int known) && known != 0)
            return known == -1;

        using Solver solver = IrSmtSolver.Create(context, 100, "qfbv");
        solver.Assert(schema);
        if (solver.Check() != Status.UNSATISFIABLE)
            return false;

        Remember(key, -1);
        return true;
    }

    private int Prove(BoolExpr schema)
    {
        using Solver solver = IrSmtSolver.Create(context, 5000, "qfbv");
        solver.Assert(schema);
        if (solver.Check() == Status.UNSATISFIABLE)
            return -1;

        solver.Reset();
        IrSmtSolver.Configure(context, solver, 5000);
        solver.Assert(context.MkNot(schema));
        return solver.Check() == Status.UNSATISFIABLE ? 1 : 0;
    }
}