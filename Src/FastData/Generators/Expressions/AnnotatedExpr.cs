using System.Linq.Expressions;
using Genbox.FastData.Internal.Analysis.Expressions;

namespace Genbox.FastData.Generators.Expressions;

/// <summary>Associates an expression with its role in the generated method.</summary>
/// <param name="Expression">The expression.</param>
/// <param name="Kind">The expression role.</param>
public readonly record struct AnnotatedExpr(Expression Expression, ExprKind Kind)
{
    /// <summary>Gets the static expression operation count, excluding containers, parameters and constants. Calls count once and loop bodies are not multiplied by iteration count.</summary>
    public int ExpressionOperationCount => ExpressionOperationCounter.Count(Expression);

    /// <summary>Creates an allocation or assignment expression annotation.</summary>
    /// <param name="expression">The expression to annotate.</param>
    /// <returns>The annotated expression.</returns>
    public static AnnotatedExpr Allocation(Expression expression) => new AnnotatedExpr(expression, ExprKind.Assignment);

    /// <summary>Creates an early-exit expression annotation.</summary>
    /// <param name="expression">The expression to annotate.</param>
    /// <returns>The annotated expression.</returns>
    public static AnnotatedExpr EarlyExit(Expression expression) => new AnnotatedExpr(expression, ExprKind.EarlyExit);
}