using System.Numerics;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerTestHelper;

public sealed class IrOptimizerRangeTests
{
    private static readonly IrVariableExpression _u32 = Read(new IrVariableId(0, IrType.U32));
    private static readonly IrVariableExpression _u32Other = Read(new IrVariableId(1, IrType.U32));
    private static readonly IrVariableExpression _i32 = Read(new IrVariableId(2, IrType.I32));

    [Fact]
    public void Simplify_OverlappingMaskConstraints_CombinesMasks()
    {
        IrExpression expression = AndAlso(Equal(And(_u32, U32(0x3C)), U32(0x14)), Equal(And(_u32, U32(0x0F)), U32(5)));
        IrBinaryExpression optimized = Assert.IsType<IrBinaryExpression>(IrOptimizer.Simplify(expression));
        IrBinaryExpression mask = Assert.IsType<IrBinaryExpression>(optimized.Left);

        IrSmtVerifier.AssertEquivalent(expression, optimized);
        Assert.Equal(BinaryOperation.Equal, optimized.Operation);
        Assert.Equal(BinaryOperation.And, mask.Operation);
        Assert.Equal(0x3FU, Assert.IsType<IrU32Literal>(mask.Right).Value);
        Assert.Equal(0x15U, Assert.IsType<IrU32Literal>(optimized.Right).Value);
    }

    [Fact]
    public async Task Simplify_ComparisonDecidedByMask_ReturnsTrue() =>

        // Before: (x & 7U) < 8U
        // After: true
        await AssertOptimizedAsync(Less(And(_u32, U32(7)), U32(8)), Bool(true));

    [Fact]
    public async Task Simplify_ComparisonDecidedByModulo_ReturnsFalse() =>

        // Before: (x % 4U) == 9U
        // After: false
        await AssertOptimizedAsync(Equal(Mod(_u32, U32(4)), U32(9)), Bool(false));

    [Fact]
    public async Task Simplify_DecidedComparisonWithTrappingOperand_IsKept()
    {
        // Before: (x % y) < 4294967295U
        // After: unchanged, since dropping the division would hide a division by zero
        IrExpression expression = Binary(BinaryOperation.LessThan, Mod(_u32, _u32Other), U32(uint.MaxValue));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task Simplify_DivisionByLiteralTimesZero_ReturnsZero() =>

        // Before: (x / 3U) * 0U
        // After: 0U
        await AssertOptimizedAsync(Multiply(Divide(_u32, U32(3)), U32(0)), U32(0));

    [Fact]
    public async Task Simplify_DivisionByNonzeroMaskedDivisorTimesZero_ReturnsZero() =>

        // Before: (100U / ((x & 7U) + 1U)) * 0U
        // After: 0U, since the divisor lies in [1, 8]
        await AssertOptimizedAsync(Multiply(Divide(U32(100), Add(And(_u32, U32(7)), U32(1))), U32(0)), U32(0));

    [Fact]
    public async Task Simplify_DivisionByPossiblyZeroMaskedDivisorTimesZero_IsKept()
    {
        // Before: (100U / (x & 7U)) * 0U
        // After: unchanged, since the divisor lies in [0, 7]
        IrExpression expression = Multiply(Divide(U32(100), And(_u32, U32(7))), U32(0));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task Simplify_DivisionByVariableTimesZero_IsKept()
    {
        // Before: (x / y) * 0U
        // After: unchanged, since y may be zero
        IrExpression expression = Multiply(Divide(_u32, _u32Other), U32(0));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public void Optimize_BoundsReadFromConstantData_ReturnsOneComparison()
    {
        IrProgramBuilder builder = new IrProgramBuilder();
        IrDataId bounds = builder.AddData("bounds", new IrPackedArrayLiteral<int>([-300, 325]));
        IrFunctionBuilder function = builder.Function("contains", IrType.Bool);
        IrVariableExpression key = Read(function.Parameter("key", IrType.I32));
        function.Define(Block(Return(AndAlso(GreaterOrEqual(key, Index(Read(bounds), I32(0))), Less(key, Index(Read(bounds), I32(1)))))));

        IrProgram input = builder.Build();
        IrProgram optimized = IrOptimizer.Optimize(input);
        IrFunction result = optimized.Resolve(function.Id);
        IrBinaryExpression comparison = Assert.IsType<IrBinaryExpression>(Assert.IsType<IrReturnStatement>(Assert.Single(result.Body.Statements)).Value);

        IrSmtVerifier.AssertEquivalent(input.Resolve(function.Id), result, input, optimized);
        Assert.Equal(BinaryOperation.LessThanOrEqual, comparison.Operation);
        Assert.Equal(624U, Assert.IsType<IrU32Literal>(comparison.Right).Value);
    }

    [Fact]
    public void Simplify_LowBitRangeAndForbiddenBit_ReturnsOneTest()
    {
        IrExpression expression = OrElse(Greater(_u32, U32(1023)), NotEqual(And(_u32, U32(16)), U32(0)));
        IrBinaryExpression optimized = Assert.IsType<IrBinaryExpression>(IrOptimizer.Simplify(expression));
        IrBinaryExpression mask = Assert.IsType<IrBinaryExpression>(optimized.Left);

        IrSmtVerifier.AssertEquivalent(expression, optimized);
        Assert.Equal(BinaryOperation.NotEqual, optimized.Operation);
        Assert.Equal(BinaryOperation.And, mask.Operation);
        Assert.Equal(~1023U | 16U, Assert.IsType<IrU32Literal>(mask.Right).Value);
    }

    [Fact]
    public void Range_LeftShiftThatWraps_ReturnsFullRange() => Assert.Equal(IrValueRange.Full(IrType.U32), RangeOf(ShiftLeft(_u32, I32(4))));

    [Fact]
    public void Range_NegativeLiteral_IsSignExtended() => Assert.Equal(new IrValueRange(BigInteger.MinusOne, BigInteger.MinusOne), RangeOf(I32(-1)));

    [Fact]
    public void Range_Mask_ReturnsMaskBounds() => Assert.Equal(new IrValueRange(0, 255), RangeOf(And(_i32, I32(0xFF))));

    [Fact]
    public void Range_MaskWithNegativeLiteral_ReturnsFullRange() => Assert.Equal(IrValueRange.Full(IrType.I32), RangeOf(And(_i32, I32(-8))));

    [Fact]
    public void Range_ModuloByLiteral_ReturnsRemainderBounds() => Assert.Equal(new IrValueRange(0, 31), RangeOf(Mod(_u32, U32(32))));

    [Fact]
    public void Range_MultiplyOfMasks_ReturnsProductBounds() => Assert.Equal(new IrValueRange(0, 255 * 15), RangeOf(Multiply(And(_u32, U32(255)), And(_u32Other, U32(15)))));

    [Fact]
    public void Range_NarrowingThatFits_KeepsRange() => Assert.Equal(new IrValueRange(0, 15), RangeOf(Convert(IrType.U8, And(_u32, U32(15)))));

    [Fact]
    public void Range_NarrowingWithoutFit_ReturnsFullRange() => Assert.Equal(IrValueRange.Full(IrType.U8), RangeOf(Convert(IrType.U8, _u32)));

    [Fact]
    public void Range_OrOfMasks_ReturnsNextPowerOfTwoBounds() => Assert.Equal(new IrValueRange(0, 15), RangeOf(Binary(BinaryOperation.Or, And(_u32, U32(9)), And(_u32Other, U32(6)))));

    [Fact]
    public void Range_RightShiftByLiteral_ShrinksRange() => Assert.Equal(new IrValueRange(0, 255), RangeOf(ShiftRight(_u32, I32(24))));

    [Fact]
    public void Simplify_RotatedBitmapIndexes_RotatesMasksAndPreservesNumericBits()
    {
        IrOptimizerOptions options = new IrOptimizerOptions { RotateBitmapIndexes = true };
        IrExpression index = And(Convert(IrType.I32, Add(_u32, U32(1))), I32(63));
        IrExpression bits = And(ShiftLeft(U64(1), index), U64(6));
        IrExpression expected = And(ShiftLeft(U64(1), And(Convert(IrType.I32, _u32), I32(63))), U64(3));

        IrSmtVerifier.AssertEquivalent(bits, IrOptimizer.Simplify(bits, options));

        foreach (BinaryOperation comparison in new[] { BinaryOperation.Equal, BinaryOperation.NotEqual })
        {
            IrExpression predicate = Binary(comparison, bits, U64(0));
            IrExpression optimized = IrOptimizer.Simplify(predicate, options);
            IrSmtVerifier.AssertEquivalent(predicate, optimized);
            Assert.Equal(IrOptimizerSnapshotFormatter.Format(IrOptimizer.Simplify(Binary(comparison, expected, U64(0)))), IrOptimizerSnapshotFormatter.Format(optimized));
        }
    }

    [Fact]
    public async Task Simplify_SignedAddOfMaskedValueTimesZero_ReturnsZero() =>

        // Before: ((x & 255) + 1) * 0
        // After: 0, since the sum cannot overflow
        await AssertOptimizedAsync(Multiply(Add(And(_i32, I32(0xFF)), I32(1)), I32(0)), I32(0));

    [Fact]
    public async Task Simplify_SignedAddOfWideMaskedValueTimesZero_IsKept()
    {
        // Before: ((x & 0x7FFFFFFF) + 1) * 0
        // After: unchanged, since the sum can overflow
        IrExpression expression = Multiply(Add(And(_i32, I32(int.MaxValue)), I32(1)), I32(0));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task Simplify_OverflowingSignedSubtractTimesZero_IsKept()
    {
        // Before: ((x & 0x7FFFFFFF) - (-1)) * 0
        // After: unchanged, since the difference can overflow
        IrExpression expression = Multiply(Subtract(And(_i32, I32(int.MaxValue)), I32(-1)), I32(0));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task Simplify_UndecidedComparison_IsKept()
    {
        // Before: (x & 7U) < 7U
        // After: unchanged, since 7 satisfies neither outcome
        IrExpression expression = Less(And(_u32, U32(7)), U32(7));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public void Range_UnsignedAddThatWraps_ReturnsFullRange() => Assert.Equal(IrValueRange.Full(IrType.U32), RangeOf(Add(_u32, U32(1))));

    [Fact]
    public void Range_Widening_KeepsRange() => Assert.Equal(new IrValueRange(0, 255), RangeOf(Convert(IrType.U64, And(_u32, U32(255)))));

    [Fact]
    public async Task Simplify_ZeroShiftedByModuloCount_ReturnsZero()
    {
        // Before: 0U << (int)(x % 32U)
        // After: 0U, since the count is always within [0, 32)
        IrExpression expression = ShiftLeft(U32(0), Convert(IrType.I32, Mod(_u32, U32(32))));

        await AssertOptimizedAsync(expression, U32(0));
    }

    [Fact]
    public async Task Simplify_ZeroShiftedByWideModuloCount_IsKept()
    {
        // Before: 0U << (int)(x % 33U)
        // After: unchanged, since a count of 32 traps
        IrExpression expression = ShiftLeft(U32(0), Convert(IrType.I32, Mod(_u32, U32(33))));

        await AssertOptimizedAsync(expression, expression);
    }

    private static IrValueRange RangeOf(IrExpression expression)
    {
        IrSmtVerifier.AssertRangeSound(expression);
        return new IrOptimizationContext(new IrOptimizerOptions(), IrTextEncoding.Utf16).Range(expression);
    }
}