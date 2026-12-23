using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerTestHelper;

public sealed class IrOptimizerSemanticsTests
{
    private static readonly IrVariableExpression[] Variables =
        [Read(new IrVariableId(0, IrType.Bool)), Read(new IrVariableId(1, IrType.Bool)), Read(new IrVariableId(2, IrType.Bool))];

    [Fact]
    public async Task Simplify_ConstantFolding_UsesDeclaredWidth()
    {
        // Before: (x * 17) * (250 + 8), evaluated as U8.
        // After: x * 34, with wrapping at eight bits.
        IrVariableExpression x = Read(new IrVariableId(0, IrType.U8));
        IrExpression expression = Multiply(Multiply(x, new IrU8Literal(17)), Add(new IrU8Literal(250), new IrU8Literal(8)));
        IrFunction function = IrOptimizer.Optimize(new IrFunction("ByteHash", IrType.U8, [new IrVariable("x", IrType.U8)], [], Block(Return(expression))));
        IrInterpreter interpreter = new IrInterpreter(new IrProgram([function]));

        await AssertOptimizedAsync(expression, Multiply(x, new IrU8Literal(34)));
        Assert.Equal(new IrU8Literal(222), interpreter.Invoke(new IrFunctionId(0, IrType.U8), new IrU8Literal(255)));
    }

    [Fact]
    public async Task Optimize_OpposingRangeOnDouble_IsNotFoldedToTrue()
    {
        // NaN makes both x < y and x >= y false.
        IrVariableExpression x = Read(new IrVariableId(0, IrType.F64));
        IrVariableExpression y = Read(new IrVariableId(1, IrType.F64));
        IrExpression expression = OrElse(Less(x, y), GreaterOrEqual(x, y));
        IrFunction function = new IrFunction("Compare", IrType.Bool, [new IrVariable("x", IrType.F64), new IrVariable("y", IrType.F64)], [], Block(Return(expression)));
        IrFunction optimized = IrOptimizer.Optimize(function);
        IrInterpreter interpreter = new IrInterpreter(new IrProgram([optimized]));

        Assert.Equal(Bool(false), interpreter.Invoke(new IrFunctionId(0, IrType.Bool), IrF64Literal.FromValue(double.NaN), IrF64Literal.FromValue(1)));
        Assert.Equal(Bool(true), interpreter.Invoke(new IrFunctionId(0, IrType.Bool), IrF64Literal.FromValue(1), IrF64Literal.FromValue(2)));
        await VerifyFunctionAsync(function, optimized);
    }

    [Fact]
    public async Task Simplify_RandomBooleanExpressions_KeepsTruthTable()
    {
        Random random = new Random(42);
        List<(IrExpression Before, IrExpression After)> samples = new List<(IrExpression, IrExpression)>(8);

        for (int i = 0; i < 20_000; i++)
        {
            IrExpression expression = CreateExpression(random, 4);
            IrExpression optimized = IrOptimizer.Simplify(expression);
            if (samples.Count < 8)
                samples.Add((expression, optimized));

            // Three Boolean variables have only eight input combinations, so this check is exhaustive and cheap.
            // Keep it independent of the SMT encoder; SMT is useful when larger input domains make enumeration expensive.
            for (int mask = 0; mask < 8; mask++)
                Assert.Equal(EvaluateBoolean(expression, mask), EvaluateBoolean(optimized, mask));
        }

        await VerifySamplesAsync(samples);
    }

    [Theory]
    [InlineData(IrTextEncoding.Utf8, false)]
    [InlineData(IrTextEncoding.Utf16, true)]
    public async Task Simplify_StringConstantComparison_UsesProgramEncoding(IrTextEncoding encoding, bool expected)
    {
        // Before: "😀" < "\uE000"
        // After: the comparison in the program's encoded code-unit order.
        IrExpression expression = Less(new IrStringLiteral("😀"), new IrStringLiteral("\uE000"));

        await AssertOptimizedAsync(expression, Bool(expected), encoding.ToString(), encoding);
    }

    private static IrExpression CreateExpression(Random random, int depth)
    {
        int choice = depth == 0 ? random.Next(3) : random.Next(12);
        return choice switch
        {
            < 3 => Variables[choice],
            3 => Bool(random.Next(2) == 0),
            < 6 => Not(CreateExpression(random, depth - 1)),
            < 9 => AndAlso(CreateExpression(random, depth - 1), CreateExpression(random, depth - 1)),
            _ => OrElse(CreateExpression(random, depth - 1), CreateExpression(random, depth - 1))
        };
    }
}