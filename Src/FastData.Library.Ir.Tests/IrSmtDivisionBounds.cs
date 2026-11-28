using System;
using System.Collections.Generic;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

#pragma warning disable IDISP001, IDISP003, IDISP004

internal static class IrSmtDivisionBounds
{
    internal static BoolExpr[] Prove(Context context, IReadOnlyList<BoolExpr> assertions, Action<uint, BoolExpr, Status>? observe = null)
    {
        Dictionary<uint, (Expr[] Parameters, BoolExpr Theorem)?> schemas = new Dictionary<uint, (Expr[], BoolExpr)?>();
        HashSet<Expr> visited = new HashSet<Expr>();
        Stack<Expr> pending = new Stack<Expr>(assertions);
        HashSet<BoolExpr> bounds = new HashSet<BoolExpr>();
        while (pending.TryPop(out Expr? expression))
        {
            if (!visited.Add(expression) || !expression.IsApp)
                continue;

            foreach (Expr child in expression.Args)
                pending.Push(child);

            if (expression.FuncDecl.DeclKind is not Z3_decl_kind.Z3_OP_BUDIV and not Z3_decl_kind.Z3_OP_BUDIV_I)
                continue;

            uint width = ((BitVecSort)expression.Sort).Size;
            if (!schemas.TryGetValue(width, out (Expr[] Parameters, BoolExpr Theorem)? schema))
            {
                BitVecExpr numerator = (BitVecExpr)context.MkFreshConst("divisionBoundNumerator", expression.Sort);
                BitVecExpr divisor = (BitVecExpr)context.MkFreshConst("divisionBoundDivisor", expression.Sort);
                BoolExpr theorem = context.MkImplies(context.MkNot(context.MkEq(divisor, context.MkBV(0, width))),
                    context.MkBVULE(context.MkBVUDiv(numerator, divisor), numerator));
                BoolExpr counterexample = context.MkNot(theorem);
                using Solver proof = IrSmtSolver.Create(context);
                // No program assertions or expected oracle result enter this
                // check. Only a universally valid bit-vector theorem may be used.
                proof.Assert(counterexample);
                Status status = proof.Check();
                observe?.Invoke(width, counterexample, status);
                schema = status == Status.UNSATISFIABLE ? (new Expr[] { numerator, divisor }, theorem) : null;
                schemas.Add(width, schema);
            }

            if (schema.HasValue)
            {
                // Instantiate exactly the proved schema. In particular, retain
                // its nonzero-divisor guard; Z3's division by zero is total.
                BoolExpr bound = (BoolExpr)schema.Value.Theorem.Substitute(schema.Value.Parameters, expression.Args).Simplify();
                if (!bound.IsTrue)
                    bounds.Add(bound);
            }
        }
        return [.. bounds];
    }
}