using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerTestHelper;

public sealed class IrOptimizerBooleanTests
{
    public static TheoryData<string, IrExpression, IrExpression> GetBooleanAlgebraExpressions()
    {
        IrVariableExpression a = Read(new IrVariableId(0, IrType.Bool));
        IrVariableExpression b = Read(new IrVariableId(1, IrType.Bool));
        IrVariableExpression c = Read(new IrVariableId(2, IrType.Bool));
        IrVariableExpression d = Read(new IrVariableId(3, IrType.Bool));

        return new TheoryData<string, IrExpression, IrExpression>
        {
            // Before: a && true, true && a, a || false, false || a
            // After: a
            { "IdentityAndRight", AndAlso(a, Bool(true)), a },
            { "IdentityAndLeft", AndAlso(Bool(true), a), a },
            { "IdentityOrRight", OrElse(a, Bool(false)), a },
            { "IdentityOrLeft", OrElse(Bool(false), a), a },

            // Before: a && false, false && a, a || true, true || a
            // After: false / true
            { "AnnihilateAndRight", AndAlso(a, Bool(false)), Bool(false) },
            { "AnnihilateAndLeft", AndAlso(Bool(false), a), Bool(false) },
            { "AnnihilateOrRight", OrElse(a, Bool(true)), Bool(true) },
            { "AnnihilateOrLeft", OrElse(Bool(true), a), Bool(true) },

            // Before: a && a, a || a
            // After: a
            { "IdempotenceAnd", AndAlso(a, a), a },
            { "IdempotenceOr", OrElse(a, a), a },

            // Before: a && !a, a || !a
            // After: false / true
            { "ComplementAnd", AndAlso(a, Not(a)), Bool(false) },
            { "ComplementOr", OrElse(a, Not(a)), Bool(true) },

            // Before: a && (a || b), a || (a && b)
            // After: a
            { "AbsorbAnd", AndAlso(a, OrElse(a, b)), a },
            { "AbsorbOr", OrElse(a, AndAlso(a, b)), a },
            { "AbsorbAndReversed", AndAlso(OrElse(b, a), a), a },
            { "AbsorbOrReversed", OrElse(AndAlso(b, a), a), a },

            // Before: (a || b) && (a || c)
            // After: a || (b && c)
            { "GatherOr", AndAlso(OrElse(a, b), OrElse(a, c)), OrElse(a, AndAlso(b, c)) },
            { "GatherOrMixedLeftRight", AndAlso(OrElse(a, b), OrElse(c, a)), OrElse(a, AndAlso(b, c)) },
            { "GatherOrMixedRightLeft", AndAlso(OrElse(b, a), OrElse(a, c)), OrElse(a, AndAlso(b, c)) },
            { "GatherOrReversed", AndAlso(OrElse(b, a), OrElse(c, a)), OrElse(a, AndAlso(b, c)) },

            // Before: (a && b) || (a && c)
            // After: a && (b || c)
            { "GatherAnd", OrElse(AndAlso(a, b), AndAlso(a, c)), AndAlso(a, OrElse(b, c)) },
            { "GatherAndMixedLeftRight", OrElse(AndAlso(a, b), AndAlso(c, a)), AndAlso(a, OrElse(b, c)) },
            { "GatherAndMixedRightLeft", OrElse(AndAlso(b, a), AndAlso(a, c)), AndAlso(a, OrElse(b, c)) },
            { "GatherAndReversed", OrElse(AndAlso(b, a), AndAlso(c, a)), AndAlso(a, OrElse(b, c)) },

            // Before: (a || (b || c)) && b
            // After: b
            { "CommuteAbsorb", AndAlso(OrElse(a, OrElse(b, c)), b), b },
            { "CommuteAbsorbReversed", AndAlso(b, OrElse(OrElse(c, b), a)), b },

            // Before: a && (b && (a || c))
            // After: a && b
            { "CommuteAbsorbAnd", AndAlso(a, AndAlso(b, OrElse(a, c))), AndAlso(a, b) },
            { "CommuteAbsorbAndReversed", AndAlso(AndAlso(OrElse(c, a), b), a), AndAlso(a, b) },

            // Before: a || (b || (a && c))
            // After: a || b
            { "CommuteAbsorbOr", OrElse(a, OrElse(b, AndAlso(a, c))), OrElse(a, b) },
            { "CommuteAbsorbOrReversed", OrElse(OrElse(AndAlso(c, a), b), a), OrElse(a, b) },

            // Before: a && (!a || b), a || (!a && b)
            // After: a && b / a || b
            { "DistributeComplementAnd", AndAlso(a, OrElse(Not(a), b)), AndAlso(a, b) },
            { "DistributeComplementAndReversed", AndAlso(OrElse(b, Not(a)), a), AndAlso(a, b) },
            { "DistributeComplementOr", OrElse(a, AndAlso(Not(a), b)), OrElse(a, b) },
            { "DistributeComplementOrReversed", OrElse(AndAlso(b, Not(a)), a), OrElse(a, b) },

            // Before: !(a || b) || (a && !b)
            // After: !b
            { "DistributeNegatedOr", OrElse(Not(OrElse(a, b)), AndAlso(a, Not(b))), Not(b) },
            { "DistributeNegatedOrReversed", OrElse(AndAlso(Not(b), a), Not(OrElse(b, a))), Not(b) },

            // Before: (a || b) || (!a || c)
            // After: true
            { "DistributeComplementTautology", OrElse(OrElse(a, b), OrElse(Not(a), c)), Bool(true) },

            // Before: !(a && b) && a
            // After: a && !b
            { "AssociateComplementAnd", AndAlso(Not(AndAlso(a, b)), a), AndAlso(a, Not(b)) },
            { "AssociateComplementAndReversed", AndAlso(b, Not(AndAlso(a, b))), AndAlso(b, Not(a)) },

            // Before: !(a || b) || a
            // After: a || !b
            { "AssociateComplementOr", OrElse(Not(OrElse(a, b)), a), OrElse(a, Not(b)) },
            { "AssociateComplementOrReversed", OrElse(b, Not(OrElse(a, b))), OrElse(b, Not(a)) },

            // Before: (a && b) && !a, (a || b) || !a
            // After: false / true
            { "AssociateContradiction", AndAlso(AndAlso(a, b), Not(a)), Bool(false) },
            { "AssociateTautology", OrElse(OrElse(a, b), Not(a)), Bool(true) },

            // Before: !a || !b, !a && !b
            // After: !(a && b) / !(a || b)
            { "DeMorganOr", OrElse(Not(a), Not(b)), Not(AndAlso(a, b)) },
            { "DeMorganAnd", AndAlso(Not(a), Not(b)), Not(OrElse(a, b)) },

            // Before: !!a
            // After: a
            { "DoubleNegation", Not(Not(a)), a },

            // Before: a && (a && b), a || (a || b)
            // After: a && b / a || b
            { "RemoveDuplicateAnd", AndAlso(a, AndAlso(a, b)), AndAlso(a, b) },
            { "RemoveDuplicateOr", OrElse(a, OrElse(a, b)), OrElse(a, b) },

            // Before: !(a || b) || (!a && c)
            // After: !a && (!b || c)
            { "GatherNegatedOr", OrElse(Not(OrElse(a, b)), AndAlso(Not(a), c)), AndAlso(Not(a), OrElse(Not(b), c)) },

            // Before: (a || b) || !(a || d)
            // After: a || b || !d
            { "DistributeNestedNegation", OrElse(OrElse(a, b), Not(OrElse(a, d))), OrElse(OrElse(a, b), Not(d)) }
        };
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Simplify_DeepLogicalChain_ReturnsBalancedTree(bool and, bool rightDeep)
    {
        // Before: eight operands in a left- or right-deep AND/OR chain
        // After: a balanced tree with the same left-to-right short-circuit order
        IrExpression[] variables = Enumerable.Range(0, 8).Select(i => (IrExpression)Read(new IrVariableId(i, IrType.Bool))).ToArray();
        IrExpression Join(IrExpression a, IrExpression b) => and ? AndAlso(a, b) : OrElse(a, b);
        IrExpression expression = rightDeep ? variables[^1] : variables[0];
        for (int i = 1; i < variables.Length; i++)
            expression = rightDeep ? Join(variables[^(i + 1)], expression) : Join(expression, variables[i]);

        IrExpression optimized = IrOptimizer.Simplify(expression);
        static int Depth(IrExpression value) => value is IrLogicalExpression logical ? 1 + Math.Max(Depth(logical.Left), Depth(logical.Right)) : 0;

        Assert.Equal(3, Depth(optimized));
        await AssertBooleanOptimizedAsync(expression, optimized, (and ? "And" : "Or") + (rightDeep ? "_RightDeep" : "_LeftDeep"));
    }

    [Theory]
    [MemberData(nameof(GetBooleanAlgebraExpressions))]
    public async Task Simplify_BooleanAlgebraExpression_ReturnsReducedExpression(string name, IrExpression expression, IrExpression expected) => await AssertBooleanOptimizedAsync(expression, expected, name);

    [Fact]
    public async Task Simplify_NotPAndROrPAndR_ReturnsR()
    {
        // Before: (!P && R) || (P && R)
        // After: R
        IrVariableExpression paramP = Read(new IrVariableId(0, IrType.Bool));
        IrVariableExpression paramR = Read(new IrVariableId(1, IrType.Bool));
        IrExpression notP = Not(paramP);
        IrExpression notPAndR = AndAlso(notP, paramR);
        IrExpression pAndR = AndAlso(paramP, paramR);
        IrExpression test = OrElse(notPAndR, pAndR);

        await AssertOptimizedAsync(test, paramR);
    }

    [Fact]
    public async Task Simplify_PAndQOrNotPAndQ_ReturnsQ()
    {
        // Before: (P && Q) || (!P && Q)
        // After: Q
        IrVariableExpression paramP = Read(new IrVariableId(0, IrType.Bool));
        IrVariableExpression paramQ = Read(new IrVariableId(1, IrType.Bool));
        IrExpression notP = Not(paramP);
        IrExpression pAndQ = AndAlso(paramP, paramQ);
        IrExpression notPAndQ = AndAlso(notP, paramQ);
        IrExpression test = OrElse(pAndQ, notPAndQ);

        await AssertOptimizedAsync(test, paramQ);
    }

    [Fact]
    public async Task Simplify_QAndPOrQAndNotP_ReturnsQ()
    {
        // Before: (Q && P) || (Q && !P)
        // After: Q
        IrVariableExpression paramP = Read(new IrVariableId(0, IrType.Bool));
        IrVariableExpression paramQ = Read(new IrVariableId(1, IrType.Bool));
        IrExpression notP = Not(paramP);
        IrExpression qAndP = AndAlso(paramQ, paramP);
        IrExpression qAndNotP = AndAlso(paramQ, notP);
        IrExpression test = OrElse(qAndP, qAndNotP);

        await AssertOptimizedAsync(test, paramQ);
    }

    [Fact]
    public async Task Simplify_RAndNotQOrRAndQ_ReturnsR()
    {
        // Before: (R && !Q) || (R && Q)
        // After: R
        IrVariableExpression paramQ = Read(new IrVariableId(0, IrType.Bool));
        IrVariableExpression paramR = Read(new IrVariableId(1, IrType.Bool));
        IrExpression notQ = Not(paramQ);
        IrExpression rAndNotQ = AndAlso(paramR, notQ);
        IrExpression rAndQ = AndAlso(paramR, paramQ);
        IrExpression test = OrElse(rAndNotQ, rAndQ);

        await AssertOptimizedAsync(test, paramR);
    }

    [Fact]
    public async Task Simplify_NestedAndAlsoWithRepeatedPredicate_KeepsSiblingPredicate()
    {
        // Before: a && (a && b)
        // After: a && b
        IrVariableExpression x = Read(new IrVariableId(0, IrType.I32));
        IrVariableExpression y = Read(new IrVariableId(1, IrType.I32));
        IrExpression a = Greater(x, I32(0));
        IrExpression b = Greater(y, I32(0));
        IrExpression expression = AndAlso(a, AndAlso(a, b));

        await AssertOptimizedAsync(expression, AndAlso(a, b));
    }

    [Fact]
    public async Task Simplify_NestedOrElseWithRepeatedPredicate_KeepsSiblingPredicate()
    {
        // Before: a || (a || b)
        // After: a || b
        IrVariableExpression x = Read(new IrVariableId(0, IrType.I32));
        IrVariableExpression y = Read(new IrVariableId(1, IrType.I32));
        IrExpression a = Greater(x, I32(0));
        IrExpression b = Greater(y, I32(0));
        IrExpression expression = OrElse(a, OrElse(a, b));

        await AssertOptimizedAsync(expression, OrElse(a, b));
    }

    [Theory]
    [InlineData(BinaryOperation.Equal, true, false, false)]
    [InlineData(BinaryOperation.Equal, false, false, true)]
    [InlineData(BinaryOperation.NotEqual, true, false, true)]
    [InlineData(BinaryOperation.NotEqual, false, false, false)]
    [InlineData(BinaryOperation.Equal, true, true, false)]
    [InlineData(BinaryOperation.Equal, false, true, true)]
    [InlineData(BinaryOperation.NotEqual, true, true, true)]
    [InlineData(BinaryOperation.NotEqual, false, true, false)]
    public void Simplify_BooleanComparisonWithConstant_ReturnsParameterOrNegation(BinaryOperation operation, bool constant, bool constantOnLeft, bool negated)
    {
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.Bool));
        IrBoolLiteral literal = Bool(constant);
        IrExpression expression = constantOnLeft ? Binary(operation, literal, parameter) : Binary(operation, parameter, literal);

        AssertReduced(expression, negated ? Not(parameter) : parameter);
    }
}