using System.Linq.Expressions;

namespace Genbox.FastData.Library.Expressions;

/// <summary>Counts static expression operations, excluding parameters, constants, and containers.</summary>
public sealed class ExpressionOperationCounter : ExpressionVisitor
{
    private int _count;

    /// <summary>Counts each operation once without multiplying loop bodies by iteration count.</summary>
    public static int Count(Expression expression)
    {
        ExpressionOperationCounter visitor = new ExpressionOperationCounter();
        visitor.Visit(expression);
        return visitor._count;
    }

    /// <inheritdoc />
    public override Expression? Visit(Expression? node)
    {
        // Count operations once; traversal still visits operands and loop bodies.
        if (node is BinaryExpression
            or UnaryExpression { NodeType: not ExpressionType.Quote }
            or TypeBinaryExpression
            or MethodCallExpression or InvocationExpression or DynamicExpression
            or MemberExpression or IndexExpression
            or ConditionalExpression or LoopExpression or SwitchExpression or GotoExpression or TryExpression
            or NewExpression or NewArrayExpression or ListInitExpression or MemberInitExpression)
            _count++;
        return base.Visit(node);
    }
}