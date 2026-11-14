using System.Threading.Tasks;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerTestHelper;

public sealed class IrOptimizerTests
{
    [Fact]
    public async Task FoldsBasicConstantMath()
    {
        // Before: 2 + 3
        // After: 5
        IrExpression expression = Add(I32(2), I32(3));

        await AssertOptimizedAsync(expression, I32(5));
    }

    [Fact]
    public async Task RemovesAdditiveIdentity()
    {
        // Before: x + 0
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Add(parameter, I32(0));

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task RemovesAdditiveIdentityLeft()
    {
        // Before: 0 + x
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Add(I32(0), parameter);

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task RemovesMultiplicativeIdentity()
    {
        // Before: 1 * x
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Multiply(I32(1), parameter);

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task RemovesMultiplicativeIdentityRight()
    {
        // Before: x * 1
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Multiply(parameter, I32(1));

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesMultiplyByZeroRight()
    {
        // Before: x * 0
        // After: 0
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Multiply(parameter, I32(0));

        await AssertOptimizedAsync(expression, I32(0));
    }

    [Fact]
    public async Task SimplifiesMultiplyByZeroLeft()
    {
        // Before: 0 * x
        // After: 0
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Multiply(I32(0), parameter);

        await AssertOptimizedAsync(expression, I32(0));
    }

    [Fact]
    public async Task SimplifiesSubtractSameExpression()
    {
        // Before: x - x
        // After: 0
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Subtract(parameter, parameter);

        await AssertOptimizedAsync(expression, I32(0));
    }

    [Fact]
    public async Task SimplifiesSubtractZero()
    {
        // Before: x - 0
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Subtract(parameter, I32(0));

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesDivisionByOne()
    {
        // IR division and modulo operate on unsigned values.
        // Before: x / 1
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = Divide(parameter, U32(1));

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesModuloByOne()
    {
        // IR division and modulo operate on unsigned values.
        // Before: x % 1
        // After: 0
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = Mod(parameter, U32(1));

        await AssertOptimizedAsync(expression, U32(0));
    }

    [Fact]
    public async Task SimplifiesConditionalToTest()
    {
        // Before: x > 0 ? true : false
        // After: x > 0
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression test = Greater(parameter, I32(0));
        IrFunction function = new IrFunction("Select", IrType.Bool, [new IrVariable("x", IrType.I32)], [],
            Block(new IrIfStatement(test, Block(Return(Bool(true))), Block(Return(Bool(false))))));

        await AssertFunctionOptimizedAsync(function, test);
    }

    [Fact]
    public async Task SimplifiesConditionalWithSameBranches()
    {
        // Before: g ? x : x
        // After: x
        IrVariableExpression guard = Read(new IrVariableId(0, IrType.Bool));
        IrVariableExpression parameter = Read(new IrVariableId(1, IrType.I32));
        IrFunction function = new IrFunction("Select", IrType.I32, [new IrVariable("g", IrType.Bool), new IrVariable("x", IrType.I32)], [],
            Block(new IrIfStatement(guard, Block(Return(parameter)), Block(Return(parameter)))));

        await AssertFunctionOptimizedAsync(function, parameter);
    }

    [Fact]
    public async Task SimplifiesConditionalToNegatedTest()
    {
        // Before: g ? false : true
        // After: !g
        IrVariableExpression guard = Read(new IrVariableId(0, IrType.Bool));
        IrFunction function = new IrFunction("Select", IrType.Bool, [new IrVariable("g", IrType.Bool)], [],
            Block(new IrIfStatement(guard, Block(Return(Bool(false))), Block(Return(Bool(true))))));

        await AssertFunctionOptimizedAsync(function, Not(guard));
    }

    [Fact]
    public async Task SimplifiesConditionalToOrElse()
    {
        // Before: g ? true : b
        // After: g || b
        IrVariableExpression guard = Read(new IrVariableId(0, IrType.Bool));
        IrVariableExpression b = Read(new IrVariableId(1, IrType.Bool));
        IrFunction function = new IrFunction("Select", IrType.Bool, [new IrVariable("g", IrType.Bool), new IrVariable("b", IrType.Bool)], [],
            Block(new IrIfStatement(guard, Block(Return(Bool(true))), Block(Return(b)))));

        await AssertFunctionOptimizedAsync(function, OrElse(guard, b));
    }

    [Fact]
    public async Task SimplifiesConditionalToAndAlso()
    {
        // Before: g ? b : false
        // After: g && b
        IrVariableExpression guard = Read(new IrVariableId(0, IrType.Bool));
        IrVariableExpression b = Read(new IrVariableId(1, IrType.Bool));
        IrFunction function = new IrFunction("Select", IrType.Bool, [new IrVariable("g", IrType.Bool), new IrVariable("b", IrType.Bool)], [],
            Block(new IrIfStatement(guard, Block(Return(b)), Block(Return(Bool(false))))));

        await AssertFunctionOptimizedAsync(function, AndAlso(guard, b));
    }

    [Fact]
    public async Task FoldsNestedAddConstants()
    {
        // IR uses unsigned modular arithmetic for this rule.
        // Before: (x + 2) + 3
        // After: x + 5
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = Add(Add(parameter, U32(2)), U32(3));

        await AssertOptimizedAsync(expression, Add(parameter, U32(5)));
    }

    [Fact]
    public async Task FoldsConstantComparison()
    {
        // Before: 3 > 2
        // After: true
        IrExpression expression = Greater(I32(3), I32(2));

        await AssertOptimizedAsync(expression, Bool(true));
    }

    [Fact]
    public async Task RangeOptimizationAndAlsoKeepsHigherBound()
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
    public async Task RangeOptimizationOrElseKeepsLowerBound()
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

    [Fact]
    public async Task OptimizerKeepsNestedAndAlsoSiblingPredicate()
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
    public async Task OptimizerKeepsNestedOrElseSiblingPredicate()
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

    [Fact]
    public async Task RangeOptimizationAndAlsoKeepsHigherBoundWhenReversed()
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
    public async Task FactorComplementReducesPAndQOrNotPAndQ()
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
    public async Task FactorComplementReducesQAndPOrQAndNotP()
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
    public async Task FactorComplementReducesNotPAndROrPAndR()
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
    public async Task FactorComplementReducesRAndNotQOrRAndQ()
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
    public async Task PreservesBitwiseOrOnInts()
    {
        // Before: 1 | 2
        // After: 3 (the IR optimizer also folds constant bitwise operations)
        IrExpression expression = Or(I32(1), I32(2));

        await AssertOptimizedAsync(expression, I32(3));
    }

    [Fact]
    public async Task SimplifiesBitwiseAndSelf()
    {
        // Before: x & x
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = And(parameter, parameter);

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBitwiseOrSelf()
    {
        // Before: x | x
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Or(parameter, parameter);

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBitwiseXorSelf()
    {
        // Before: x ^ x
        // After: 0
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Xor(parameter, parameter);

        await AssertOptimizedAsync(expression, I32(0));
    }

    [Fact]
    public async Task SimplifiesBitwiseAndZeroRight()
    {
        // Before: x & 0
        // After: 0
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = And(parameter, I32(0));

        await AssertOptimizedAsync(expression, I32(0));
    }

    [Fact]
    public async Task SimplifiesBitwiseAndZeroLeft()
    {
        // Before: 0 & x
        // After: 0
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = And(I32(0), parameter);

        await AssertOptimizedAsync(expression, I32(0));
    }

    [Fact]
    public async Task SimplifiesBitwiseOrZeroRight()
    {
        // Before: x | 0
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Or(parameter, I32(0));

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBitwiseOrZeroLeft()
    {
        // Before: 0 | x
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Or(I32(0), parameter);

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBitwiseXorZeroRight()
    {
        // Before: x ^ 0
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Xor(parameter, I32(0));

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBitwiseXorZeroLeft()
    {
        // Before: 0 ^ x
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Xor(I32(0), parameter);

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBitwiseAndAllOnesRightSigned()
    {
        // Before: x & -1
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = And(parameter, I32(-1));

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBitwiseAndAllOnesLeftSigned()
    {
        // Before: -1 & x
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = And(I32(-1), parameter);

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBitwiseOrAllOnesRightSigned()
    {
        // Before: x | -1
        // After: -1
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Or(parameter, I32(-1));

        await AssertOptimizedAsync(expression, I32(-1));
    }

    [Fact]
    public async Task SimplifiesBitwiseOrAllOnesLeftSigned()
    {
        // Before: -1 | x
        // After: -1
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Or(I32(-1), parameter);

        await AssertOptimizedAsync(expression, I32(-1));
    }

    [Fact]
    public async Task SimplifiesBitwiseXorAllOnesRightSigned()
    {
        // Before: x ^ -1
        // After: ~x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Xor(parameter, I32(-1));

        await AssertOptimizedAsync(expression, Complement(parameter));
    }

    [Fact]
    public async Task SimplifiesBitwiseXorAllOnesLeftSigned()
    {
        // Before: -1 ^ x
        // After: ~x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Xor(I32(-1), parameter);

        await AssertOptimizedAsync(expression, Complement(parameter));
    }

    [Fact]
    public async Task SimplifiesBitwiseAndAllOnesUnsigned()
    {
        // Before: x & uint.MaxValue
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = And(parameter, U32(uint.MaxValue));

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBitwiseAndAllOnesUnsignedLeft()
    {
        // Before: uint.MaxValue & x
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = And(U32(uint.MaxValue), parameter);

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBitwiseOrAllOnesUnsigned()
    {
        // Before: x | uint.MaxValue
        // After: uint.MaxValue
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = Or(parameter, U32(uint.MaxValue));

        await AssertOptimizedAsync(expression, U32(uint.MaxValue));
    }

    [Fact]
    public async Task SimplifiesBitwiseOrAllOnesUnsignedLeft()
    {
        // Before: uint.MaxValue | x
        // After: uint.MaxValue
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = Or(U32(uint.MaxValue), parameter);

        await AssertOptimizedAsync(expression, U32(uint.MaxValue));
    }

    [Fact]
    public async Task SimplifiesBitwiseXorAllOnesUnsigned()
    {
        // Before: x ^ uint.MaxValue
        // After: ~x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = Xor(parameter, U32(uint.MaxValue));

        await AssertOptimizedAsync(expression, Complement(parameter));
    }

    [Fact]
    public async Task SimplifiesBitwiseXorAllOnesUnsignedLeft()
    {
        // Before: uint.MaxValue ^ x
        // After: ~x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = Xor(U32(uint.MaxValue), parameter);

        await AssertOptimizedAsync(expression, Complement(parameter));
    }

    [Fact]
    public async Task SimplifiesXorCancellationLeft()
    {
        // Before: (x ^ y) ^ x
        // After: y
        IrVariableExpression x = Read(new IrVariableId(0, IrType.I32));
        IrVariableExpression y = Read(new IrVariableId(1, IrType.I32));
        IrExpression inner = Xor(x, y);
        IrExpression expression = Xor(inner, x);

        await AssertOptimizedAsync(expression, y);
    }

    [Fact]
    public async Task SimplifiesXorCancellationRight()
    {
        // Before: x ^ (y ^ x)
        // After: y
        IrVariableExpression x = Read(new IrVariableId(0, IrType.I32));
        IrVariableExpression y = Read(new IrVariableId(1, IrType.I32));
        IrExpression inner = Xor(y, x);
        IrExpression expression = Xor(x, inner);

        await AssertOptimizedAsync(expression, y);
    }

    [Fact]
    public async Task SimplifiesXorCancellationAlternative()
    {
        // Before: (x ^ y) ^ y
        // After: x
        IrVariableExpression x = Read(new IrVariableId(0, IrType.I32));
        IrVariableExpression y = Read(new IrVariableId(1, IrType.I32));
        IrExpression inner = Xor(x, y);
        IrExpression expression = Xor(inner, y);

        await AssertOptimizedAsync(expression, x);
    }

    [Fact]
    public async Task SimplifiesLeftShiftByZero()
    {
        // IR shifts use unsigned values and I32 counts.
        // Before: x << 0
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = ShiftLeft(parameter, I32(0));

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesRightShiftByZero()
    {
        // IR shifts use unsigned values and I32 counts.
        // Before: x >> 0
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = ShiftRight(parameter, I32(0));

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task KeepsZeroLeftShiftWithUnboundedCount()
    {
        // An out-of-range count traps even when the shifted value is zero.
        // Before: 0 << x
        // After: 0 << x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = ShiftLeft(U32(0), parameter);

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task KeepsZeroRightShiftWithUnboundedCount()
    {
        // An out-of-range count traps even when the shifted value is zero.
        // Before: 0 >> x
        // After: 0 >> x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = ShiftRight(U32(0), parameter);

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task SimplifiesZeroLeftShiftWithMaskedCount()
    {
        // Before: 0 << (x & 31)
        // After: 0
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = ShiftLeft(U32(0), And(parameter, I32(31)));

        await AssertOptimizedAsync(expression, U32(0));
    }

    [Fact]
    public async Task SimplifiesZeroRightShiftWithMaskedCount()
    {
        // Before: 0 >> (x & 31)
        // After: 0
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = ShiftRight(U32(0), And(parameter, I32(31)));

        await AssertOptimizedAsync(expression, U32(0));
    }

    [Fact]
    public async Task KeepsZeroShiftWithOversizedMask()
    {
        // A mask of 32 still admits the out-of-range count 32.
        // Before: 0 << (x & 32)
        // After: 0 << (x & 32)
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = ShiftLeft(U32(0), And(parameter, I32(32)));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task KeepsOrderedStringSelfComparison()
    {
        // Ordered string comparisons trap on null, so s < s is not always false.
        // Before: s < s
        // After: s < s
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.String));
        IrExpression expression = Less(parameter, parameter);

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task SimplifiesStringEqualSelf()
    {
        // String equality is total, including for null.
        // Before: s == s
        // After: true
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.String));
        IrExpression expression = Equal(parameter, parameter);

        await AssertOptimizedAsync(expression, Bool(true));
    }

    [Fact]
    public async Task SimplifiesLessThanSelf()
    {
        // Before: x < x
        // After: false
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Less(parameter, parameter);

        await AssertOptimizedAsync(expression, Bool(false));
    }

    [Fact]
    public async Task SimplifiesLessThanOrEqualSelf()
    {
        // Before: x <= x
        // After: true
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = LessOrEqual(parameter, parameter);

        await AssertOptimizedAsync(expression, Bool(true));
    }

    [Fact]
    public async Task SimplifiesGreaterThanSelf()
    {
        // Before: x > x
        // After: false
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Greater(parameter, parameter);

        await AssertOptimizedAsync(expression, Bool(false));
    }

    [Fact]
    public async Task SimplifiesGreaterThanOrEqualSelf()
    {
        // Before: x >= x
        // After: true
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = GreaterOrEqual(parameter, parameter);

        await AssertOptimizedAsync(expression, Bool(true));
    }

    [Fact]
    public async Task SimplifiesMinLessThanOrEqual()
    {
        // Before: int.MinValue <= x
        // After: true
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = LessOrEqual(I32(int.MinValue), parameter);

        await AssertOptimizedAsync(expression, Bool(true));
    }

    [Fact]
    public async Task SimplifiesMinGreaterThan()
    {
        // Before: int.MinValue > x
        // After: false
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Greater(I32(int.MinValue), parameter);

        await AssertOptimizedAsync(expression, Bool(false));
    }

    [Fact]
    public async Task SimplifiesMaxGreaterThanOrEqual()
    {
        // Before: int.MaxValue >= x
        // After: true
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = GreaterOrEqual(I32(int.MaxValue), parameter);

        await AssertOptimizedAsync(expression, Bool(true));
    }

    [Fact]
    public async Task SimplifiesMaxLessThan()
    {
        // Before: int.MaxValue < x
        // After: false
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Less(I32(int.MaxValue), parameter);

        await AssertOptimizedAsync(expression, Bool(false));
    }

    [Fact]
    public async Task SimplifiesLessThanMin()
    {
        // Before: x < int.MinValue
        // After: false
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Less(parameter, I32(int.MinValue));

        await AssertOptimizedAsync(expression, Bool(false));
    }

    [Fact]
    public async Task SimplifiesGreaterThanOrEqualMin()
    {
        // Before: x >= int.MinValue
        // After: true
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = GreaterOrEqual(parameter, I32(int.MinValue));

        await AssertOptimizedAsync(expression, Bool(true));
    }

    [Fact]
    public async Task SimplifiesGreaterThanMax()
    {
        // Before: x > int.MaxValue
        // After: false
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Greater(parameter, I32(int.MaxValue));

        await AssertOptimizedAsync(expression, Bool(false));
    }

    [Fact]
    public async Task SimplifiesLessThanOrEqualMax()
    {
        // Before: x <= int.MaxValue
        // After: true
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = LessOrEqual(parameter, I32(int.MaxValue));

        await AssertOptimizedAsync(expression, Bool(true));
    }

    [Fact]
    public async Task SimplifiesUnsignedLessThanMin()
    {
        // Before: x < 0u
        // After: false
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = Less(parameter, U32(0));

        await AssertOptimizedAsync(expression, Bool(false));
    }

    [Fact]
    public async Task SimplifiesUnsignedMaxLessThan()
    {
        // Before: uint.MaxValue < x
        // After: false
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = Less(U32(uint.MaxValue), parameter);

        await AssertOptimizedAsync(expression, Bool(false));
    }

    [Fact]
    public async Task SimplifiesUnsignedLessThanOrEqualMax()
    {
        // Before: x <= uint.MaxValue
        // After: true
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = LessOrEqual(parameter, U32(uint.MaxValue));

        await AssertOptimizedAsync(expression, Bool(true));
    }

    [Fact]
    public async Task SimplifiesUnsignedGreaterThanOrEqualMin()
    {
        // Before: x >= 0u
        // After: true
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = GreaterOrEqual(parameter, U32(0));

        await AssertOptimizedAsync(expression, Bool(true));
    }

    [Fact]
    public async Task SimplifiesAllOnesMinusX()
    {
        // Before: -1 - x
        // After: ~x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Subtract(I32(-1), parameter);

        await AssertOptimizedAsync(expression, Complement(parameter));
    }

    [Fact]
    public async Task SimplifiesMultiplyByMinusOne()
    {
        // Before: x * -1
        // After: -x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Multiply(parameter, I32(-1));

        await AssertOptimizedAsync(expression, Subtract(I32(0), parameter));
    }

    [Fact]
    public async Task SimplifiesMultiplyByMinusOneLeft()
    {
        // Before: -1 * x
        // After: -x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Multiply(I32(-1), parameter);

        await AssertOptimizedAsync(expression, Subtract(I32(0), parameter));
    }

    [Fact]
    public async Task SimplifiesBoolEqualsTrue()
    {
        // Before: b == true
        // After: b
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.Bool));
        IrExpression expression = Equal(parameter, Bool(true));

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBoolEqualsFalse()
    {
        // Before: b == false
        // After: !b
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.Bool));
        IrExpression expression = Equal(parameter, Bool(false));

        await AssertOptimizedAsync(expression, Not(parameter));
    }

    [Fact]
    public async Task SimplifiesBoolNotEqualsTrue()
    {
        // Before: b != true
        // After: !b
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.Bool));
        IrExpression expression = NotEqual(parameter, Bool(true));

        await AssertOptimizedAsync(expression, Not(parameter));
    }

    [Fact]
    public async Task SimplifiesBoolNotEqualsFalse()
    {
        // Before: b != false
        // After: b
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.Bool));
        IrExpression expression = NotEqual(parameter, Bool(false));

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBoolEqualsTrueLeftConstant()
    {
        // Before: true == b
        // After: b
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.Bool));
        IrExpression expression = Equal(Bool(true), parameter);

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBoolEqualsFalseLeftConstant()
    {
        // Before: false == b
        // After: !b
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.Bool));
        IrExpression expression = Equal(Bool(false), parameter);

        await AssertOptimizedAsync(expression, Not(parameter));
    }

    [Fact]
    public async Task SimplifiesBoolNotEqualsFalseLeftConstant()
    {
        // Before: false != b
        // After: b
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.Bool));
        IrExpression expression = NotEqual(Bool(false), parameter);

        await AssertOptimizedAsync(expression, parameter);
    }

    [Fact]
    public async Task SimplifiesBoolNotEqualsTrueLeftConstant()
    {
        // Before: true != b
        // After: !b
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.Bool));
        IrExpression expression = NotEqual(Bool(true), parameter);

        await AssertOptimizedAsync(expression, Not(parameter));
    }

    [Theory]
    [MemberData(nameof(GetSemiComplexExpressions))]
    public async Task OptimizesSemiComplexExpressions(string name, IrFunction function, IrExpression expected) => await AssertFunctionOptimizedAsync(function, expected, name);

    public static TheoryData<string, IrFunction, IrExpression> GetSemiComplexExpressions()
    {
        IrVariableExpression x = Read(new IrVariableId(0, IrType.U32));
        IrVariableExpression y = Read(new IrVariableId(1, IrType.U32));
        IrVariableExpression b = Read(new IrVariableId(2, IrType.Bool));
        IrVariable[] parameters = [new IrVariable("x", IrType.U32), new IrVariable("y", IrType.U32), new IrVariable("b", IrType.Bool)];
        IrFunction Function(IrExpression value) => new IrFunction("Evaluate", value.Type, parameters, [], Block(Return(value)));

        return new TheoryData<string, IrFunction, IrExpression>
        {
            // Before: (x + 0) * 1 + (2 + 3)
            // After: x + 5
            { "ArithmeticChain", Function(Add(Multiply(Add(x, U32(0)), U32(1)), Add(U32(2), U32(3)))), Add(x, U32(5)) },

            // Before: (x > 3 && x > 5) ? true : false
            // After: x > 5
            {
                "RangeConditional", new IrFunction("Select", IrType.Bool, parameters, [],
                    Block(new IrIfStatement(AndAlso(Greater(x, U32(3)), Greater(x, U32(5))), Block(Return(Bool(true))), Block(Return(Bool(false)))))),
                Greater(x, U32(5))
            },

            // Before: (x ^ x) | (y & 0)
            // After: 0
            { "BitwiseMix", Function(Or(Xor(x, x), And(y, U32(0)))), U32(0) },

            // Before: (x << 0) + (0 >> (y & 31))
            // After: x
            { "ShiftMix", Function(Add(ShiftLeft(x, I32(0)), ShiftRight(U32(0), Convert(IrType.I32, And(y, U32(31)))))), x },

            // Before: (b && true) || false
            // After: b
            { "BooleanMix", Function(OrElse(AndAlso(b, Bool(true)), Bool(false))), b }
        };
    }

    [Theory]
    [MemberData(nameof(GetBooleanAlgebraExpressions))]
    public async Task BooleanAlgebraEquivalence(string name, IrExpression expression, IrExpression expected) => await AssertBooleanOptimizedAsync(expression, expected, name);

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
    public async Task BalancesLogicalTrees(bool and, bool rightDeep)
    {
        // Before: eight operands in a left- or right-deep AND/OR chain
        // After: a balanced tree with the same left-to-right short-circuit order
        IrExpression[] variables = Enumerable.Range(0, 8).Select(i => (IrExpression)Read(new IrVariableId(i, IrType.Bool))).ToArray();
        IrExpression Join(IrExpression a, IrExpression b) => and ? AndAlso(a, b) : OrElse(a, b);
        IrExpression expression = rightDeep ? variables[^1] : variables[0];
        for (int i = 1; i < variables.Length; i++)
            expression = rightDeep ? Join(variables[^(i + 1)], expression) : Join(expression, variables[i]);
        IrExpression optimized = IrOptimizer.Simplify(expression);
        int Depth(IrExpression value) => value is IrLogicalExpression logical ? 1 + Math.Max(Depth(logical.Left), Depth(logical.Right)) : 0;

        Assert.Equal(3, Depth(optimized));
        await AssertBooleanOptimizedAsync(expression, optimized, name: (and ? "And" : "Or") + (rightDeep ? "_RightDeep" : "_LeftDeep"));
    }

    [Theory]
    [InlineData(BinaryOperation.Subtract, 17U, 5U, 12U)]
    [InlineData(BinaryOperation.Multiply, 17U, 5U, 85U)]
    [InlineData(BinaryOperation.Divide, 17U, 5U, 3U)]
    [InlineData(BinaryOperation.Modulo, 17U, 5U, 2U)]
    public async Task FoldsIntegralConstantMath(BinaryOperation operation, uint left, uint right, uint expected)
    {
        // Before: an arithmetic operation on two constants
        // After: its literal result
        IrExpression expression = Binary(operation, U32(left), U32(right));

        await AssertOptimizedAsync(expression, U32(expected), name: operation.ToString());
    }

    [Theory]
    [InlineData(BinaryOperation.Equal, false)]
    [InlineData(BinaryOperation.NotEqual, true)]
    [InlineData(BinaryOperation.LessThan, false)]
    [InlineData(BinaryOperation.LessThanOrEqual, false)]
    [InlineData(BinaryOperation.GreaterThan, true)]
    [InlineData(BinaryOperation.GreaterThanOrEqual, true)]
    public async Task FoldsConstantComparisons(BinaryOperation operation, bool expected)
    {
        // Before: 3 compared with 2
        // After: the literal comparison result
        IrExpression expression = Binary(operation, I32(3), I32(2));

        await AssertOptimizedAsync(expression, Bool(expected), name: operation.ToString());
    }

    [Theory]
    [InlineData(BinaryOperation.Equal, true)]
    [InlineData(BinaryOperation.NotEqual, false)]
    public async Task ComparesEqualityWithItself(BinaryOperation operation, bool expected)
    {
        // Before: x == x / x != x
        // After: true / false
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrExpression expression = Binary(operation, parameter, parameter);

        await AssertOptimizedAsync(expression, Bool(expected), name: operation.ToString());
    }

    [Fact]
    public async Task OptimizesCallArguments()
    {
        // Before: f(2 + 3, b && true)
        // After: f(5, b)
        IrFunctionId function = new IrFunctionId(0, IrType.I32);
        IrVariableExpression b = Read(new IrVariableId(0, IrType.Bool));
        IrExpression expression = Call(function, Add(I32(2), I32(3)), AndAlso(b, Bool(true)));

        await AssertOptimizedAsync(expression, Call(function, I32(5), b));
    }

    [Theory]
    [MemberData(nameof(GetComparisonRanges))]
    public async Task OptimizesComparisonRanges(string name, IrExpression expression, IrExpression expected) => await AssertOptimizedAsync(expression, expected, name);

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
}