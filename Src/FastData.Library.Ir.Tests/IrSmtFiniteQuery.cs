using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// Every term is owned by the caller's disposable context.
#pragma warning disable IDISP001, IDISP003, IDISP004

internal sealed class IrSmtFiniteQuery(Context context, IReadOnlySet<FuncDecl>? retainedOperations = null)
{
    // Translation caches belong to one query. Reusing this facade never imports
    // definitions, finite widths, or congruence applications from an earlier call.
    internal BoolExpr[] Encode(IReadOnlyList<BoolExpr> assertions) => new Query(context, retainedOperations).Encode(assertions);

    private sealed class Query(Context context, IReadOnlySet<FuncDecl>? retainedOperations)
    {
        private readonly Dictionary<Expr, Expr> _definitions = new Dictionary<Expr, Expr>();
        private readonly Dictionary<Expr, Expr> _values = new Dictionary<Expr, Expr>();
        private readonly Dictionary<(Expr, Expr), BoolExpr> _equalities = new Dictionary<(Expr, Expr), BoolExpr>();
        private readonly Dictionary<Expr, Expr> _data = new Dictionary<Expr, Expr>();
        private readonly HashSet<Expr> _ground = new HashSet<Expr>();
        private readonly HashSet<Expr> _active = new HashSet<Expr>();
        private readonly HashSet<Expr> _seen = new HashSet<Expr>();
        private readonly Dictionary<BigInteger, long> _literals = new Dictionary<BigInteger, long>();
        private readonly Dictionary<FuncDecl, List<Expr>> _applications = new Dictionary<FuncDecl, List<Expr>>();
        private readonly HashSet<Expr> _integers = new HashSet<Expr>();
        private uint _integerWidth;

        private static bool IsData(Sort sort) => sort is DatatypeSort && sort.Name.ToString() is "externalHistory" or "externalEvent";

        internal BoolExpr[] Encode(IReadOnlyList<BoolExpr> assertions)
        {
            foreach (BoolExpr assertion in assertions)
            {
                if (!assertion.IsEq)
                    continue;

                Expr[] arguments = assertion.Args;
                if (IsData(arguments[0].Sort) && arguments[0].IsConst && arguments[0].FuncDecl.DeclKind == Z3_decl_kind.Z3_OP_UNINTERPRETED)
                    _definitions.TryAdd(arguments[0], arguments[1]);
            }

            foreach (BoolExpr assertion in assertions)
                Scan(assertion);

            // Only equality and comparison with zero observe integer values here.
            // K symbolic leaves need at most K distinct unnamed values of each sign,
            // in addition to ALL literal values. Width grows with the actual query;
            // arbitrary exception classes are never collapsed into one "other" code.
            long positive = 5;
            long negative = -1;
            foreach (BigInteger literal in _literals.Keys.ToArray())
            {
                if (literal >= 0 && literal <= 4)
                    _literals[literal] = (long)literal;
                else
                    _literals[literal] = literal.Sign < 0 ? negative-- : positive++;
            }

            long needed = Math.Max(positive + _integers.Count, -negative + _integers.Count);
            _integerWidth = 4;
            while ((1L << ((int)_integerWidth - 1)) - 1 < needed)
                _integerWidth++;

            foreach (Expr integer in _integers)
                _values.Add(integer, context.MkFreshConst("finite_integer", context.MkBitVecSort(_integerWidth)));

            foreach (List<Expr> applications in _applications.Values)
            {
                foreach (Expr application in applications)
                {
                    if (!_values.ContainsKey(application))
                        _values.Add(application, context.MkFreshConst("finite_call", application.Sort));
                }
            }

            List<BoolExpr> result = assertions.Select(assertion => (BoolExpr)Rewrite(assertion)).ToList();
            foreach (List<Expr> applications in _applications.Values)
            {
                for (int left = 0; left < applications.Count; left++)
                {
                    for (int right = left + 1; right < applications.Count; right++)
                    {
                        Expr a = applications[left];
                        Expr b = applications[right];
                        BoolExpr sameArguments = (BoolExpr)context.MkAnd(a.Args.Zip(b.Args, Equal).ToArray()).Simplify();
                        if (!sameArguments.IsFalse)
                            result.Add((BoolExpr)context.MkImplies(sameArguments, context.MkEq(_values[a], _values[b])).Simplify());
                    }
                }
            }
            return result.ToArray();
        }

        private void Scan(Expr expression)
        {
            if (!_seen.Add(expression))
                return;

            if (expression.IsVar || expression.IsQuantifier)
                throw new NotSupportedException("Finite queries require ground expressions.");

            if (IsData(expression.Sort))
                RequireGround(expression);
            else if (expression is not BoolExpr and not BitVecExpr and not IntExpr)
                throw new NotSupportedException("The query uses an unsupported theory.");

            if (expression is IntNum literal)
                _literals.TryAdd(literal.BigInteger, 0);
            else if (!expression.IsNumeral && expression.FuncDecl.DeclKind == Z3_decl_kind.Z3_OP_UNINTERPRETED)
            {
                if (expression is IntExpr)
                    _integers.Add(expression);

                if (retainedOperations?.Contains(expression.FuncDecl) == true
                    && (expression is not BitVecExpr and not BoolExpr || expression.Args.Any(argument => argument is not BitVecExpr)))
                    throw new NotSupportedException("Only Boolean/bit-vector results with bit-vector arguments retain native congruence.");

                if (expression.NumArgs != 0 && retainedOperations?.Contains(expression.FuncDecl) != true)
                {
                    if (IsData(expression.Sort))
                        throw new NotSupportedException("History-producing functions are not ground constructors.");

                    if (!_applications.TryGetValue(expression.FuncDecl, out List<Expr>? applications))
                    {
                        applications = new List<Expr>();
                        _applications.Add(expression.FuncDecl, applications);
                    }

                    applications.Add(expression);
                }
            }
            else if (expression is IntExpr && !expression.IsITE)
                throw new NotSupportedException("Integer arithmetic needs the original verifier.");

            if (expression.IsApp)
            {
                Expr[] arguments = expression.Args;
                if (arguments.Any(argument => argument is IntExpr) && !expression.IsEq && !expression.IsDistinct && !expression.IsITE)
                {
                    bool order = expression.IsGE || expression.IsGT || expression.IsLE || expression.IsLT;
                    if (!order || arguments.Length != 2 || !arguments.Any(argument => argument is IntNum zero && zero.BigInteger.IsZero))
                        throw new NotSupportedException("Only integer equality and order relative to zero are supported.");
                }

                if (arguments.Any(argument => IsData(argument.Sort)) && !IsData(expression.Sort)
                    && expression.FuncDecl.DeclKind != Z3_decl_kind.Z3_OP_UNINTERPRETED && !expression.IsEq && !expression.IsDistinct)
                    throw new NotSupportedException("Datatype selectors need the original verifier.");

                foreach (Expr child in arguments)
                    Scan(child);
            }
        }

        private void RequireGround(Expr expression)
        {
            if (_ground.Contains(expression))
                return;

            if (!_active.Add(expression))
                throw new NotSupportedException("Cyclic history definitions are unsupported.");

            if (_definitions.TryGetValue(expression, out Expr? definition))
                RequireGround(definition);
            else if (expression.IsITE)
            {
                RequireGround(expression.Args[1]);
                RequireGround(expression.Args[2]);
            }
            else if (expression.FuncDecl.DeclKind == Z3_decl_kind.Z3_OP_DT_CONSTRUCTOR)
            {
                foreach (Expr child in expression.Args)
                {
                    if (IsData(child.Sort))
                        RequireGround(child);
                }
            }
            else
                throw new NotSupportedException("A history is not a finite constructor/ITE value.");

            _active.Remove(expression);
            _ground.Add(expression);
        }

        private Expr Data(Expr expression)
        {
            if (_data.TryGetValue(expression, out Expr? existing))
                return existing;

            Expr result = _definitions.TryGetValue(expression, out Expr? definition) ? Data(definition) : expression;
            _data.Add(expression, result);
            return result;
        }

        private BoolExpr Equal(Expr left, Expr right)
        {
            if (!IsData(left.Sort))
                return (BoolExpr)context.MkEq(Rewrite(left), Rewrite(right)).Simplify();

            left = Data(left);
            right = Data(right);
            if (left.Equals(right))
                return context.MkTrue();

            if (left.Id > right.Id)
                (left, right) = (right, left);

            if (_equalities.TryGetValue((left, right), out BoolExpr? existing))
                return existing;

            BoolExpr result;
            if (left.IsITE)
                result = (BoolExpr)context.MkITE((BoolExpr)Rewrite(left.Args[0]), Equal(left.Args[1], right), Equal(left.Args[2], right));
            else if (right.IsITE)
                result = (BoolExpr)context.MkITE((BoolExpr)Rewrite(right.Args[0]), Equal(left, right.Args[1]), Equal(left, right.Args[2]));
            else if (!left.FuncDecl.Equals(right.FuncDecl))
                result = context.MkFalse();
            else
                result = context.MkAnd(left.Args.Zip(right.Args, Equal).ToArray());

            result = (BoolExpr)result.Simplify();
            _equalities.Add((left, right), result);
            return result;
        }

        private Expr Rewrite(Expr expression)
        {
            if (_values.TryGetValue(expression, out Expr? existing))
                return existing;

            Expr result;
            if (expression is IntNum literal)
                result = context.MkBV(unchecked((ulong)_literals[literal.BigInteger]), _integerWidth);
            else if (expression.IsNumeral || expression.IsConst)
                result = expression;
            else if (expression.IsEq)
                result = Equal(expression.Args[0], expression.Args[1]);
            else if (expression.IsDistinct)
            {
                Expr[] arguments = expression.Args;
                List<BoolExpr> distinct = new List<BoolExpr>();
                for (int left = 0; left < arguments.Length; left++)
                {
                    for (int right = left + 1; right < arguments.Length; right++)
                        distinct.Add(context.MkNot(Equal(arguments[left], arguments[right])));
                }
                result = context.MkAnd(distinct.ToArray());
            }
            else if (expression.IsITE)
                result = context.MkITE((BoolExpr)Rewrite(expression.Args[0]), Rewrite(expression.Args[1]), Rewrite(expression.Args[2]));
            else if (expression.Args.Any(argument => argument is IntExpr))
            {
                BitVecExpr left = (BitVecExpr)Rewrite(expression.Args[0]);
                BitVecExpr right = (BitVecExpr)Rewrite(expression.Args[1]);
                result = expression switch
                {
                    { IsGE: true } => context.MkBVSGE(left, right),
                    { IsGT: true } => context.MkBVSGT(left, right),
                    { IsLE: true } => context.MkBVSLE(left, right),
                    _ => context.MkBVSLT(left, right)
                };
            }
            else
                result = expression.FuncDecl.Apply(expression.Args.Select(Rewrite).ToArray());

            _values.Add(expression, result);
            return result;
        }
    }
}