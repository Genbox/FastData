using System.Collections.Generic;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

// One comparison/Boolean case owns these exact symbolic definitions and hints.
// Variable frames, expression-value caches, and source-read regions stay local
// to each encoder/evaluation point. No state survives its owning Z3 context.
internal sealed class IrSmtBoundedState(Dictionary<Expr, Expr>? definitions = null)
{
    internal Dictionary<Expr, Expr> SharedValues { get; } = new Dictionary<Expr, Expr>();
    internal Dictionary<Expr, Expr> Definitions { get; } = definitions ?? new Dictionary<Expr, Expr>();
    internal Dictionary<BoolExpr, bool> Feasibility { get; } = new Dictionary<BoolExpr, bool>();
    internal List<BoolExpr>? Decisions { get; init; }
    internal IrSmtLoopLemmas? LoopLemmas { get; set; }
}