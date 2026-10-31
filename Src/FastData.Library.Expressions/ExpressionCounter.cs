using System.Linq.Expressions;

namespace Genbox.FastData.Library.Expressions;

/// <summary>Counts expression visitor entries, including parameters, constants, and null children.</summary>
public sealed class ExpressionCounter : ExpressionVisitor
{
    /// <summary>Gets the number of entries visited.</summary>
    public int Count { get; private set; }

    /// <summary>Counts visitor entries for the supplied expression tree.</summary>
    public static int CountNodes(Expression expression)
    {
        ExpressionCounter counter = new ExpressionCounter();
        counter.Visit(expression);
        return counter.Count;
    }

    /// <inheritdoc />
    public override Expression? Visit(Expression? node)
    {
        Count++;
        return base.Visit(node);
    }
}