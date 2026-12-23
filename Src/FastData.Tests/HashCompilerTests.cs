using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Tests;

public sealed class HashCompilerTests
{
    [Fact]
    public void Compile_DeepExpression_CompletesOrThrowsInsufficientExecutionStackException()
    {
        // Built iteratively: a + a + a + ... (left-deep). Compiling recurses, so the guard must fail it before the stack overflows.
        IrExpression a = IrFactory.Read(new IrVariableId(0, IrType.U32));
        IrExpression sum = a;

        for (int i = 1; i < 200_000; i++)
            sum = IrFactory.Add(sum, a);

        HashProgram program = new HashProgram(new IrFunction("Test", IrType.U32, [new IrVariable("a", IrType.U32), new IrVariable("b", IrType.U32)], [], IrFactory.Block(IrFactory.Return(sum))), [], 0, 0);
        Exception? error = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                HashCompiler.Compile<Func<uint, uint, uint>>(program);
            }
            catch (Exception exception)
            {
                error = exception;
            }
        }, 1024 * 1024);

        thread.Start();
        thread.Join();

        if (error != null)
            Assert.IsType<InsufficientExecutionStackException>(error);
    }

    [Fact]
    public void Compile_U16Multiply_WrapsAtWordBoundary()
    {
        Func<ushort, ushort, uint> func = HashCompiler.Compile<Func<ushort, ushort, uint>>(Program(IrType.U16, IrType.U16, BinaryOperation.Multiply));

        Assert.Equal((uint)((300 * 300) & 0xFFFF), func(300, 300));
    }

    [Fact]
    public void Compile_U32Add_WrapsAtUInt32Boundary()
    {
        Func<uint, uint, uint> func = HashCompiler.Compile<Func<uint, uint, uint>>(Program(IrType.U32, IrType.U32, BinaryOperation.Add));

        Assert.Equal(1u, func(uint.MaxValue, 2));
    }

    [Theory]
    [InlineData(BinaryOperation.Add, 200, 100, 44)]
    [InlineData(BinaryOperation.Subtract, 5, 10, 251)]
    [InlineData(BinaryOperation.Multiply, 20, 20, 144)]
    public void Compile_U8Arithmetic_WrapsAtByteBoundary(BinaryOperation operation, byte left, byte right, uint expected)
    {
        Func<byte, byte, uint> func = HashCompiler.Compile<Func<byte, byte, uint>>(Program(IrType.U8, IrType.U8, operation));

        Assert.Equal(expected, func(left, right));
    }

    [Fact]
    public void Compile_U8ShiftLeft_WrapsAtByteBoundary()
    {
        Func<byte, int, uint> func = HashCompiler.Compile<Func<byte, int, uint>>(Program(IrType.U8, IrType.I32, BinaryOperation.ShiftLeft));

        Assert.Equal(0xF0u, func(0xFF, 4));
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