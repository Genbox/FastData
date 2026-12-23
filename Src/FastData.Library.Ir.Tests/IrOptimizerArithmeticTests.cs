using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerTestHelper;

public sealed class IrOptimizerArithmeticTests
{
    public static TheoryData<string, IrExpression, IrExpression> GetArithmeticReductions()
    {
        IrVariableExpression signed = Read(new IrVariableId(0, IrType.I32));
        IrVariableExpression unsigned = Read(new IrVariableId(0, IrType.U32));
        IrExpression unboundedLeftShift = ShiftLeft(U32(0), signed);
        IrExpression unboundedRightShift = ShiftRight(U32(0), signed);
        IrExpression oversizedShift = ShiftLeft(U32(0), And(signed, I32(32)));
        return new TheoryData<string, IrExpression, IrExpression>
        {
            { "FoldsBasicConstantMath", Add(I32(2), I32(3)), I32(5) },
            { "RemovesAdditiveIdentity", Add(signed, I32(0)), signed },
            { "RemovesAdditiveIdentityLeft", Add(I32(0), signed), signed },
            { "RemovesMultiplicativeIdentity", Multiply(I32(1), signed), signed },
            { "RemovesMultiplicativeIdentityRight", Multiply(signed, I32(1)), signed },
            { "SimplifiesMultiplyByZeroRight", Multiply(signed, I32(0)), I32(0) },
            { "SimplifiesMultiplyByZeroLeft", Multiply(I32(0), signed), I32(0) },
            { "SimplifiesSubtractSameExpression", Subtract(signed, signed), I32(0) },
            { "SimplifiesSubtractZero", Subtract(signed, I32(0)), signed },

            { "SimplifiesDivisionByOne", Divide(unsigned, U32(1)), unsigned },
            { "SimplifiesModuloByOne", Mod(unsigned, U32(1)), U32(0) },
            { "FoldsNestedAddConstants", Add(Add(unsigned, U32(2)), U32(3)), Add(unsigned, U32(5)) },

            { "PreservesBitwiseOrOnInts", Or(I32(1), I32(2)), I32(3) },
            { "SimplifiesBitwiseAndSelf", And(signed, signed), signed },
            { "SimplifiesBitwiseOrSelf", Or(signed, signed), signed },
            { "SimplifiesBitwiseXorSelf", Xor(signed, signed), I32(0) },

            { "SimplifiesLeftShiftByZero", ShiftLeft(unsigned, I32(0)), unsigned },
            { "SimplifiesRightShiftByZero", ShiftRight(unsigned, I32(0)), unsigned },

            // An out-of-range shift still traps when the shifted value is zero.
            { "KeepsZeroLeftShiftWithUnboundedCount", unboundedLeftShift, unboundedLeftShift },
            { "KeepsZeroRightShiftWithUnboundedCount", unboundedRightShift, unboundedRightShift },
            { "SimplifiesZeroLeftShiftWithMaskedCount", ShiftLeft(U32(0), And(signed, I32(31))), U32(0) },
            { "SimplifiesZeroRightShiftWithMaskedCount", ShiftRight(U32(0), And(signed, I32(31))), U32(0) },
            { "KeepsZeroShiftWithOversizedMask", oversizedShift, oversizedShift },

            { "SimplifiesUnsignedMaxLessThan", Less(U32(uint.MaxValue), unsigned), Bool(false) },
            { "SimplifiesAllOnesMinusX", Subtract(I32(-1), signed), Complement(signed) },
            { "SimplifiesMultiplyByMinusOne", Multiply(signed, I32(-1)), Subtract(I32(0), signed) },
            { "SimplifiesMultiplyByMinusOneLeft", Multiply(I32(-1), signed), Subtract(I32(0), signed) }
        };
    }

    [Theory]
    [InlineData(BinaryOperation.Subtract, 17U, 5U, 12U)]
    [InlineData(BinaryOperation.Multiply, 17U, 5U, 85U)]
    [InlineData(BinaryOperation.Divide, 17U, 5U, 3U)]
    [InlineData(BinaryOperation.Modulo, 17U, 5U, 2U)]
    public async Task Simplify_IntegralConstantMath_FoldsToLiteral(BinaryOperation operation, uint left, uint right, uint expected)
    {
        // Before: an arithmetic operation on two constants
        // After: its literal result
        IrExpression expression = Binary(operation, U32(left), U32(right));

        await AssertOptimizedAsync(expression, U32(expected), operation.ToString());
    }

    [Theory]
    [MemberData(nameof(GetArithmeticReductions))]
    public Task Simplify_ArithmeticExpression_ReturnsReducedExpression(string name, IrExpression expression, IrExpression expected) => AssertOptimizedAsync(expression, expected, testName: name);

    [Theory]
    [InlineData(BinaryOperation.And, false, false)]
    [InlineData(BinaryOperation.And, true, false)]
    [InlineData(BinaryOperation.And, false, true)]
    [InlineData(BinaryOperation.And, true, true)]
    [InlineData(BinaryOperation.Or, false, false)]
    [InlineData(BinaryOperation.Or, true, false)]
    [InlineData(BinaryOperation.Or, false, true)]
    [InlineData(BinaryOperation.Or, true, true)]
    [InlineData(BinaryOperation.ExclusiveOr, false, false)]
    [InlineData(BinaryOperation.ExclusiveOr, true, false)]
    [InlineData(BinaryOperation.ExclusiveOr, false, true)]
    [InlineData(BinaryOperation.ExclusiveOr, true, true)]
    public void Simplify_BitwiseAllOnes_ReturnsOperandAllOnesOrComplement(BinaryOperation operation, bool constantOnLeft, bool unsigned)
    {
        IrLiteral allOnes = unsigned ? U32(uint.MaxValue) : I32(-1);
        IrVariableExpression parameter = Read(new IrVariableId(0, allOnes.Type));
        IrExpression expression = constantOnLeft ? Binary(operation, allOnes, parameter) : Binary(operation, parameter, allOnes);
        IrExpression expected = operation switch
        {
            BinaryOperation.And => parameter,
            BinaryOperation.Or => allOnes,
            _ => Complement(parameter)
        };

        AssertReduced(expression, expected);
    }

    [Theory]
    [InlineData(BinaryOperation.And, false)]
    [InlineData(BinaryOperation.And, true)]
    [InlineData(BinaryOperation.Or, false)]
    [InlineData(BinaryOperation.Or, true)]
    [InlineData(BinaryOperation.ExclusiveOr, false)]
    [InlineData(BinaryOperation.ExclusiveOr, true)]
    public void Simplify_BitwiseZero_ReturnsZeroOrOperand(BinaryOperation operation, bool constantOnLeft)
    {
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrI32Literal zero = I32(0);
        IrExpression expression = constantOnLeft ? Binary(operation, zero, parameter) : Binary(operation, parameter, zero);
        IrExpression expected = operation == BinaryOperation.And ? zero : parameter;

        AssertReduced(expression, expected);
    }

    [Fact]
    public async Task Simplify_XorWithRepeatedInnerRight_ReturnsInnerLeft()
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
    public async Task Simplify_XorWithRepeatedInnerLeft_ReturnsInnerRight()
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
    public async Task Simplify_XorWithNestedRightOperand_CancelsRepeatedOperand()
    {
        // Before: x ^ (y ^ x)
        // After: y
        IrVariableExpression x = Read(new IrVariableId(0, IrType.I32));
        IrVariableExpression y = Read(new IrVariableId(1, IrType.I32));
        IrExpression inner = Xor(y, x);
        IrExpression expression = Xor(x, inner);

        await AssertOptimizedAsync(expression, y);
    }
}