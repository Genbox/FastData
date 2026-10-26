using System.Linq.Expressions;

namespace Genbox.FastData.Internal.Analysis.Expressions;

internal sealed class ExpressionOperationCounter : ExpressionVisitor
{
    private int _count;

    internal static int Count(Expression expression)
    {
        ExpressionOperationCounter visitor = new ExpressionOperationCounter();
        visitor.Visit(expression);
        return visitor._count;
    }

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