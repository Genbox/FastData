using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerTestHelper;

public sealed class IrOptimizerComparisonTests
{
    public static TheoryData<string, IrExpression, IrExpression> GetComparisonReductions()
    {
        IrVariableExpression signed = Read(new IrVariableId(0, IrType.I32));
        IrVariableExpression unsigned = Read(new IrVariableId(0, IrType.U32));
        IrVariableExpression text = Read(new IrVariableId(0, IrType.String));
        IrExpression orderedTextComparison = Less(text, text);
        return new TheoryData<string, IrExpression, IrExpression>
        {
            // Ordered string comparisons can trap on null. Equality accepts null operands.
            { "KeepsOrderedStringSelfComparison", orderedTextComparison, orderedTextComparison },
            { "SimplifiesStringEqualSelf", Equal(text, text), Bool(true) },

            { "SimplifiesLessThanSelf", Less(signed, signed), Bool(false) },
            { "SimplifiesLessThanOrEqualSelf", LessOrEqual(signed, signed), Bool(true) },
            { "SimplifiesGreaterThanSelf", Greater(signed, signed), Bool(false) },
            { "SimplifiesGreaterThanOrEqualSelf", GreaterOrEqual(signed, signed), Bool(true) },

            { "SimplifiesMinLessThanOrEqual", LessOrEqual(I32(int.MinValue), signed), Bool(true) },
            { "SimplifiesMinGreaterThan", Greater(I32(int.MinValue), signed), Bool(false) },
            { "SimplifiesMaxGreaterThanOrEqual", GreaterOrEqual(I32(int.MaxValue), signed), Bool(true) },
            { "SimplifiesMaxLessThan", Less(I32(int.MaxValue), signed), Bool(false) },
            { "SimplifiesLessThanMin", Less(signed, I32(int.MinValue)), Bool(false) },
            { "SimplifiesGreaterThanOrEqualMin", GreaterOrEqual(signed, I32(int.MinValue)), Bool(true) },
            { "SimplifiesGreaterThanMax", Greater(signed, I32(int.MaxValue)), Bool(false) },
            { "SimplifiesLessThanOrEqualMax", LessOrEqual(signed, I32(int.MaxValue)), Bool(true) },

            { "SimplifiesUnsignedLessThanMin", Less(unsigned, U32(0)), Bool(false) },
            { "SimplifiesUnsignedLessThanOrEqualMax", LessOrEqual(unsigned, U32(uint.MaxValue)), Bool(true) },
            { "SimplifiesUnsignedGreaterThanOrEqualMin", GreaterOrEqual(unsigned, U32(0)), Bool(true) }
        };
    }

    public static TheoryData<string, IrExpression, IrExpression> GetComparisonRanges()
    {
        IrVariableExpression x = Read(new IrVariableId(0, IrType.I32));
        return new TheoryData<string, IrExpression, IrExpression>
        {
            // Before: x >= 3 && x >= 5 / x >= 3 || x >= 5
            // After: x >= 5 / x >= 3
            { "AndGreaterOrEqual", AndAlso(GreaterOrEqual(x, I32(3)), GreaterOrEqual(x, I32(5))), GreaterOrEqual(x, I32(5)) },
            { "OrGreaterOrEqual", OrElse(GreaterOrEqual(x, I32(3)), GreaterOrEqual(x, I32(5))), GreaterOrEqual(x, I32(3)) },

            // Before: x < 3 && x < 5 / x < 3 || x < 5
            // After: x < 3 / x < 5
            { "AndLess", AndAlso(Less(x, I32(3)), Less(x, I32(5))), Less(x, I32(3)) },
            { "OrLess", OrElse(Less(x, I32(3)), Less(x, I32(5))), Less(x, I32(5)) },

            // Before: x <= 3 && x <= 5 / x <= 3 || x <= 5
            // After: x <= 3 / x <= 5
            { "AndLessOrEqual", AndAlso(LessOrEqual(x, I32(3)), LessOrEqual(x, I32(5))), LessOrEqual(x, I32(3)) },
            { "OrLessOrEqual", OrElse(LessOrEqual(x, I32(3)), LessOrEqual(x, I32(5))), LessOrEqual(x, I32(5)) },

            // Before: x >= 3 && x <= 3
            // After: x == 3
            { "SinglePoint", AndAlso(GreaterOrEqual(x, I32(3)), LessOrEqual(x, I32(3))), Equal(x, I32(3)) },

            // Before: x > 3 && x < 3 / x < 3 && x >= 3
            // After: false
            { "Contradiction", AndAlso(Greater(x, I32(3)), Less(x, I32(3))), Bool(false) },
            { "ExclusiveBounds", AndAlso(Less(x, I32(3)), GreaterOrEqual(x, I32(3))), Bool(false) },

            // Before: x > 3 || x < 3
            // After: x != 3
            { "ExcludePoint", OrElse(Greater(x, I32(3)), Less(x, I32(3))), NotEqual(x, I32(3)) },

            // Before: x > 3 || x <= 3
            // After: true
            { "CoverDomain", OrElse(Greater(x, I32(3)), LessOrEqual(x, I32(3))), Bool(true) }
        };
    }

    [Theory]
    [InlineData(BinaryOperation.Equal, true)]
    [InlineData(BinaryOperation.NotEqual, false)]
    public async Task Simplify_IntegerComparedWithItself_ReturnsConstant(BinaryOperation operation, bool expected)
    {
        // Before: x == x / x != x
        // After: true / false
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Binary(operation, parameter, parameter);

        await AssertOptimizedAsync(expression, Bool(expected), operation.ToString());
    }

    [Theory]
    [InlineData(BinaryOperation.Equal, false)]
    [InlineData(BinaryOperation.NotEqual, true)]
    [InlineData(BinaryOperation.LessThan, false)]
    [InlineData(BinaryOperation.LessThanOrEqual, false)]
    [InlineData(BinaryOperation.GreaterThan, true)]
    [InlineData(BinaryOperation.GreaterThanOrEqual, true)]
    public async Task Simplify_ConstantComparison_ReturnsLiteral(BinaryOperation operation, bool expected)
    {
        // Before: 3 compared with 2
        // After: the literal comparison result
        IrExpression expression = Binary(operation, I32(3), I32(2));

        await AssertOptimizedAsync(expression, Bool(expected), operation.ToString());
    }

    [Theory]
    [MemberData(nameof(GetComparisonReductions))]
    public Task Simplify_ComparisonExpression_ReturnsReducedExpression(string name, IrExpression expression, IrExpression expected) => AssertOptimizedAsync(expression, expected, testName: name);

    [Theory]
    [MemberData(nameof(GetComparisonRanges))]
    public async Task Simplify_ComparisonRanges_ReturnsReducedExpression(string name, IrExpression expression, IrExpression expected) => await AssertOptimizedAsync(expression, expected, name);

    [Fact]
    public async Task Simplify_AndAlsoWithAscendingLowerBounds_KeepsHigherBound()
    {
        // Before: (x > 3) && (x > 5)
        // After: x > 5
        IrVariableExpression param = Read(new IrVariableId(0, IrType.I32));
        IrI32Literal const3 = I32(3);
        IrI32Literal const5 = I32(5);
        IrExpression greaterThan3 = Greater(param, const3);
        IrExpression greaterThan5 = Greater(param, const5);
        IrExpression combined = AndAlso(greaterThan3, greaterThan5);

        await AssertOptimizedAsync(combined, Greater(param, I32(5)));
    }

    [Fact]
    public async Task Simplify_AndAlsoWithDescendingLowerBounds_KeepsHigherBound()
    {
        // Before: (x > 5) && (x > 3)
        // After: x > 5
        IrVariableExpression param = Read(new IrVariableId(0, IrType.I32));
        IrI32Literal const3 = I32(3);
        IrI32Literal const5 = I32(5);
        IrExpression greaterThan3 = Greater(param, const3);
        IrExpression greaterThan5 = Greater(param, const5);
        IrExpression combined = AndAlso(greaterThan5, greaterThan3);

        await AssertOptimizedAsync(combined, Greater(param, I32(5)));
    }

    [Fact]
    public async Task Simplify_OrElseWithLowerBounds_KeepsLowerBound()
    {
        // Before: (x > 3) || (x > 5)
        // After: x > 3
        IrVariableExpression param = Read(new IrVariableId(0, IrType.I32));
        IrI32Literal const3 = I32(3);
        IrI32Literal const5 = I32(5);
        IrExpression greaterThan3 = Greater(param, const3);
        IrExpression greaterThan5 = Greater(param, const5);
        IrExpression combined = OrElse(greaterThan3, greaterThan5);

        await AssertOptimizedAsync(combined, Greater(param, I32(3)));
    }
}