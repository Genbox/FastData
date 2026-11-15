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

    private static IrValueRange RangeOf(IrExpression expression)
    {
        IrSmtVerifier.AssertRangeSound(expression);
        return new IrOptimizationContext(new IrOptimizerOptions(), IrTextEncoding.Utf16).Range(expression);
    }

    [Fact]
    public async Task ZeroShiftedByModuloCountFolds()
    {
        // Before: 0U << (int)(x % 32U)
        // After: 0U, since the count is always within [0, 32)
        IrExpression expression = ShiftLeft(U32(0), Convert(IrType.I32, Mod(_u32, U32(32))));

        await AssertOptimizedAsync(expression, U32(0));
    }

    [Fact]
    public async Task ZeroShiftedByWideModuloCountIsKept()
    {
        // Before: 0U << (int)(x % 33U)
        // After: unchanged, since a count of 32 traps
        IrExpression expression = ShiftLeft(U32(0), Convert(IrType.I32, Mod(_u32, U32(33))));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task DivisionByLiteralIsDiscardable() =>

        // Before: (x / 3U) * 0U
        // After: 0U
        await AssertOptimizedAsync(Multiply(Divide(_u32, U32(3)), U32(0)), U32(0));

    [Fact]
    public async Task DivisionByMaskedDivisorIsDiscardable() =>

        // Before: (100U / ((x & 7U) + 1U)) * 0U
        // After: 0U, since the divisor lies in [1, 8]
        await AssertOptimizedAsync(Multiply(Divide(U32(100), Add(And(_u32, U32(7)), U32(1))), U32(0)), U32(0));

    [Fact]
    public async Task DivisionByVariableIsKept()
    {
        // Before: (x / y) * 0U
        // After: unchanged, since y may be zero
        IrExpression expression = Multiply(Divide(_u32, _u32Other), U32(0));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task DivisionByMaskedDivisorThatMayBeZeroIsKept()
    {
        // Before: (100U / (x & 7U)) * 0U
        // After: unchanged, since the divisor lies in [0, 7]
        IrExpression expression = Multiply(Divide(U32(100), And(_u32, U32(7))), U32(0));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task SignedAddOfMaskedValueIsDiscardable() =>

        // Before: ((x & 255) + 1) * 0
        // After: 0, since the sum cannot overflow
        await AssertOptimizedAsync(Multiply(Add(And(_i32, I32(0xFF)), I32(1)), I32(0)), I32(0));

    [Fact]
    public async Task SignedAddOfWideMaskedValueIsKept()
    {
        // Before: ((x & 0x7FFFFFFF) + 1) * 0
        // After: unchanged, since the sum can overflow
        IrExpression expression = Multiply(Add(And(_i32, I32(int.MaxValue)), I32(1)), I32(0));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task SignedSubtractOfMaskedValuesIsKeptWhenItCanOverflow()
    {
        // Before: ((x & 0x7FFFFFFF) - (-1)) * 0
        // After: unchanged, since the difference can overflow
        IrExpression expression = Multiply(Subtract(And(_i32, I32(int.MaxValue)), I32(-1)), I32(0));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task ComparisonDecidedByMaskFoldsToTrue() =>

        // Before: (x & 7U) < 8U
        // After: true
        await AssertOptimizedAsync(Less(And(_u32, U32(7)), U32(8)), Bool(true));

    [Fact]
    public async Task ComparisonDecidedByModuloFoldsToFalse() =>

        // Before: (x % 4U) == 9U
        // After: false
        await AssertOptimizedAsync(Equal(Mod(_u32, U32(4)), U32(9)), Bool(false));

    [Fact]
    public async Task UndecidedComparisonIsKept()
    {
        // Before: (x & 7U) < 7U
        // After: unchanged, since 7 satisfies neither outcome
        IrExpression expression = Less(And(_u32, U32(7)), U32(7));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public async Task DecidedComparisonWithTrappingOperandIsKept()
    {
        // Before: (x % y) < 4294967295U
        // After: unchanged, since dropping the division would hide a division by zero
        IrExpression expression = Binary(BinaryOperation.LessThan, Mod(_u32, _u32Other), U32(uint.MaxValue));

        await AssertOptimizedAsync(expression, expression);
    }

    [Fact]
    public void ModuloByLiteralBoundsTheRemainder() => Assert.Equal(new IrValueRange(0, 31), RangeOf(Mod(_u32, U32(32))));

    [Fact]
    public void MaskBoundsTheValue() => Assert.Equal(new IrValueRange(0, 255), RangeOf(And(_i32, I32(0xFF))));

    [Fact]
    public void MaskWithNegativeLiteralIsUnbounded() => Assert.Equal(IrValueRange.Full(IrType.I32), RangeOf(And(_i32, I32(-8))));

    [Fact]
    public void WideningKeepsTheRange() => Assert.Equal(new IrValueRange(0, 255), RangeOf(Convert(IrType.U64, And(_u32, U32(255)))));

    [Fact]
    public void NarrowingWithoutFitIsUnbounded() => Assert.Equal(IrValueRange.Full(IrType.U8), RangeOf(Convert(IrType.U8, _u32)));

    [Fact]
    public void NarrowingThatFitsKeepsTheRange() => Assert.Equal(new IrValueRange(0, 15), RangeOf(Convert(IrType.U8, And(_u32, U32(15)))));

    [Fact]
    public void RightShiftByLiteralShrinksTheRange() => Assert.Equal(new IrValueRange(0, 255), RangeOf(ShiftRight(_u32, I32(24))));

    [Fact]
    public void LeftShiftThatWrapsIsUnbounded() => Assert.Equal(IrValueRange.Full(IrType.U32), RangeOf(ShiftLeft(_u32, I32(4))));

    [Fact]
    public void UnsignedAddThatWrapsIsUnbounded() => Assert.Equal(IrValueRange.Full(IrType.U32), RangeOf(Add(_u32, U32(1))));

    [Fact]
    public void MultiplyOfMasksUsesTheProduct() => Assert.Equal(new IrValueRange(0, 255 * 15), RangeOf(Multiply(And(_u32, U32(255)), And(_u32Other, U32(15)))));

    [Fact]
    public void OrBoundsToTheNextPowerOfTwo() => Assert.Equal(new IrValueRange(0, 15), RangeOf(Binary(BinaryOperation.Or, And(_u32, U32(9)), And(_u32Other, U32(6)))));

    [Fact]
    public void LiteralRangeIsSignExtended() => Assert.Equal(new IrValueRange(BigInteger.MinusOne, BigInteger.MinusOne), RangeOf(I32(-1)));
}