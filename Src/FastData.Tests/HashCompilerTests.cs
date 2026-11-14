using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Tests;

public sealed class HashCompilerTests
{
    [Theory]
    [InlineData(BinaryOperation.Add, 200, 100, 44)]
    [InlineData(BinaryOperation.Subtract, 5, 10, 251)]
    [InlineData(BinaryOperation.Multiply, 20, 20, 144)]
    public void U8ArithmeticWrapsAtByteBoundary(BinaryOperation operation, byte left, byte right, uint expected)
    {
        Func<byte, byte, uint> func = HashCompiler.Compile<Func<byte, byte, uint>>(Program(IrType.U8, IrType.U8, operation));

        Assert.Equal(expected, func(left, right));
    }

    [Fact]
    public void U16MultiplyWrapsAtWordBoundary()
    {
        Func<ushort, ushort, uint> func = HashCompiler.Compile<Func<ushort, ushort, uint>>(Program(IrType.U16, IrType.U16, BinaryOperation.Multiply));

        Assert.Equal((uint)((300 * 300) & 0xFFFF), func(300, 300));
    }

    [Fact]
    public void U8ShiftLeftWrapsAtByteBoundary()
    {
        Func<byte, int, uint> func = HashCompiler.Compile<Func<byte, int, uint>>(Program(IrType.U8, IrType.I32, BinaryOperation.ShiftLeft));

        Assert.Equal(0xF0u, func(0xFF, 4));
    }

    [Fact]
    public void U32ArithmeticIsUnchanged()
    {
        Func<uint, uint, uint> func = HashCompiler.Compile<Func<uint, uint, uint>>(Program(IrType.U32, IrType.U32, BinaryOperation.Add));

        Assert.Equal(1u, func(uint.MaxValue, 2));
    }

    private static HashProgram Program(IrType valueType, IrType operandType, BinaryOperation operation)
    {
        IrVariable[] parameters = [new IrVariable("a", valueType), new IrVariable("b", operandType)];
        IrExpression left = IrFactory.Read(new IrVariableId(0, valueType));
        IrExpression right = IrFactory.Read(new IrVariableId(1, operandType));

        // Widen the result so truncation of the arithmetic itself is observable.
        IrExpression result = new IrConversionExpression(IrType.U32, ConversionKind.Numeric, IrFactory.Binary(operation, left, right));
        IrBlock body = IrFactory.Block(IrFactory.Return(result));
        return new HashProgram(new IrFunction("Test", IrType.U32, parameters, [], body), [], 0, 0);
    }
}