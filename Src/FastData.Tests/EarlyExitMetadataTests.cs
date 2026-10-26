using System.Linq.Expressions;
using Genbox.FastData.Generators.Expressions;

namespace Genbox.FastData.Tests;

public class EarlyExitMetadataTests
{
    [Fact]
    public void Instructions_CountOperationsInTheExitCondition()
    {
        ParameterExpression key = Expression.Parameter(typeof(int), "key");
        AnnotatedExpr comparison = AnnotatedExpr.EarlyExit(Expression.LessThan(key, Expression.Constant(10)));
        AnnotatedExpr range = AnnotatedExpr.EarlyExit(Expression.OrElse(comparison.Expression, Expression.GreaterThan(key, Expression.Constant(20))));

        Assert.Equal(1, comparison.ExpressionOperationCount);
        Assert.Equal(3, range.ExpressionOperationCount);
    }
}