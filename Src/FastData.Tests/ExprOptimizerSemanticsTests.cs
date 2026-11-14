using System.Globalization;
using System.Linq.Expressions;
using static System.Linq.Expressions.Expression;
using static Genbox.FastData.Library.Expressions.Optimizer.ExprOptimizer;

namespace Genbox.FastData.Tests;

public sealed class ExprOptimizerSemanticsTests
{
    private static readonly ParameterExpression[] Variables = [Parameter(typeof(bool), "a"), Parameter(typeof(bool), "b"), Parameter(typeof(bool), "c")];

    [Fact]
    public void RandomBooleanExpressionsKeepTheirTruthTable()
    {
        Random random = new Random(42);

        for (int i = 0; i < 20_000; i++)
        {
            Expression expression = CreateExpression(random, 4);
            Expression optimized = Visit(expression);

            for (int mask = 0; mask < 8; mask++)
                Assert.True(Evaluate(expression, mask) == Evaluate(optimized, mask), expression + " became " + optimized);
        }
    }

    [Fact]
    public void NegatedOrWithUnrelatedAndIsNotOverSimplified()
    {
        // !(a || b) || (a && !c) is true for a=true, c=false. It must not collapse to !a && (!b || a).
        Expression expression = OrElse(Not(OrElse(Variables[0], Variables[1])), AndAlso(Variables[0], Not(Variables[2])));
        Expression mirrored = OrElse(Not(OrElse(Variables[0], Variables[1])), AndAlso(Not(Variables[2]), Variables[0]));

        foreach (Expression candidate in new[] { expression, mirrored })
        {
            Expression optimized = Visit(candidate);

            for (int mask = 0; mask < 8; mask++)
                Assert.True(Evaluate(candidate, mask) == Evaluate(optimized, mask), candidate + " became " + optimized);
        }
    }

    [Fact]
    public void OpposingRangeOnDoubleIsNotFoldedToTrue()
    {
        // NaN makes both x < y and x >= y false
        ParameterExpression x = Parameter(typeof(double), "x");
        ParameterExpression y = Parameter(typeof(double), "y");
        Expression expression = OrElse(LessThan(x, y), GreaterThanOrEqual(x, y));

        Func<double, double, bool> actual = Lambda<Func<double, double, bool>>(Visit(expression), x, y).Compile();

        Assert.False(actual(double.NaN, 1));
        Assert.True(actual(1, 2));
    }

    [Fact]
    public void RangesOnNullableAreNotFolded()
    {
        // A lifted comparison with null is false, so x >= 5 || x < 5 is not always true
        ParameterExpression x = Parameter(typeof(int?), "x");
        Expression five = Constant(5, typeof(int?));
        Expression[] expressions =
        [
            OrElse(GreaterThanOrEqual(x, five), LessThan(x, five)),
            OrElse(GreaterThanOrEqual(x, five), LessThanOrEqual(x, five)),
            OrElse(GreaterThan(x, five), LessThan(x, five))
        ];

        foreach (Expression expression in expressions)
        {
            Func<int?, bool> original = Lambda<Func<int?, bool>>(expression, x).Compile();
            Func<int?, bool> actual = Lambda<Func<int?, bool>>(Visit(expression), x).Compile();

            foreach (int? input in new int?[] { null, 4, 5, 6 })
                Assert.True(original(input) == actual(input), expression + " differs for " + (input?.ToString(CultureInfo.InvariantCulture) ?? "null"));
        }
    }

    [Fact]
    public void FloatConstantsAreNotReassociated()
    {
        // (x + 1e20f) + -1e20f is 0 for x = 1, while x + (1e20f + -1e20f) is 1
        ParameterExpression x = Parameter(typeof(float), "x");
        Expression expression = Add(Add(x, Constant(1e20f)), Constant(-1e20f));

        Func<float, float> original = Lambda<Func<float, float>>(expression, x).Compile();
        Func<float, float> actual = Lambda<Func<float, float>>(Visit(expression), x).Compile();

        Assert.Equal(BitConverter.SingleToInt32Bits(original(1f)), BitConverter.SingleToInt32Bits(actual(1f)));
    }

    private static Expression CreateExpression(Random random, int depth)
    {
        int choice = depth == 0 ? random.Next(3) : random.Next(12);

        switch (choice)
        {
            case < 3:
                return Variables[choice];
            case 3:
                return Constant(random.Next(2) == 0);
            case < 6:
                return Not(CreateExpression(random, depth - 1));
            case < 9:
                return AndAlso(CreateExpression(random, depth - 1), CreateExpression(random, depth - 1));
            default:
                return OrElse(CreateExpression(random, depth - 1), CreateExpression(random, depth - 1));
        }
    }

    private static bool Evaluate(Expression expression, int mask)
    {
        switch (expression)
        {
            case ParameterExpression parameter:
                return (mask & (1 << Array.IndexOf(Variables, parameter))) != 0;
            case ConstantExpression constant:
                return (bool)constant.Value!;
            case UnaryExpression { NodeType: ExpressionType.Not } unary:
                return !Evaluate(unary.Operand, mask);
            case BinaryExpression { NodeType: ExpressionType.AndAlso } binary:
                return Evaluate(binary.Left, mask) && Evaluate(binary.Right, mask);
            case BinaryExpression { NodeType: ExpressionType.OrElse } binary:
                return Evaluate(binary.Left, mask) || Evaluate(binary.Right, mask);
            case ConditionalExpression conditional:
                return Evaluate(conditional.Test, mask) ? Evaluate(conditional.IfTrue, mask) : Evaluate(conditional.IfFalse, mask);
            default:
                throw new InvalidOperationException("Unexpected node: " + expression.NodeType);
        }
    }
}