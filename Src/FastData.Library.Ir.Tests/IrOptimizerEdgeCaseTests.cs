using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Optimization;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;
using static IrOptimizerTestHelper;

public sealed class IrOptimizerEdgeCaseTests
{
    [Fact]
    public async Task Optimize_ConditionalWithConstantFalse_ReturnsFalseBranch()
    {
        // Before: false ? 1 : x
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrFunction function = new IrFunction("Select", IrType.I32, [new IrVariable("x", IrType.I32)], [],
            Block(new IrIfStatement(Bool(false), Block(Return(I32(1))), Block(Return(parameter)))));

        await AssertFunctionOptimizedAsync(function, parameter);
    }

    [Fact]
    public async Task Optimize_ConditionalWithConstantTrue_ReturnsTrueBranch()
    {
        // Before: true ? x : 1
        // After: x
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.I32));
        IrFunction function = new IrFunction("Select", IrType.I32, [new IrVariable("x", IrType.I32)], [],
            Block(new IrIfStatement(Bool(true), Block(Return(parameter)), Block(Return(I32(1))))));

        await AssertFunctionOptimizedAsync(function, parameter);
    }

    [Fact]
    public async Task Simplify_FloatComparedWithItself_IsNotFolded()
    {
        // Before: x == x, for a floating-point x
        // After: x == x, since NaN is unequal to itself
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.F32));
        IrExpression expression = Equal(parameter, parameter);
        IrFunction function = new IrFunction("Compare", IrType.Bool, [new IrVariable("x", IrType.F32)], [], Block(Return(expression)));
        IrInterpreter interpreter = new IrInterpreter(new IrProgram([IrOptimizer.Optimize(function)]));

        await AssertOptimizedAsync(expression, expression);
        Assert.Equal(Bool(false), interpreter.Invoke(new IrFunctionId(0, IrType.Bool), IrF32Literal.FromValue(float.NaN)));
        Assert.Equal(Bool(true), interpreter.Invoke(new IrFunctionId(0, IrType.Bool), IrF32Literal.FromValue(-0.0f)));
    }

    [Fact]
    public async Task Simplify_IndexOnConstantArray_ReturnsConstant()
    {
        // Before: [7, 42][1]
        // After: 42
        IrExpression expression = Index(new IrPackedArrayLiteral<int>([7, 42]), I32(1));

        await AssertOptimizedAsync(expression, I32(42));
    }

    [Fact]
    public async Task Simplify_FieldOfConstantRecord_ReturnsConstant()
    {
        // Before: record.Value, where the immutable Value field is 13
        // After: 13
        IrRecordId record = new IrRecordId(0);
        IrExpression expression = Field(new IrRecordLiteral(record, [I32(13)]), new IrFieldId(record, 0, IrType.I32));

        await AssertOptimizedAsync(expression, I32(13));
    }

    [Fact]
    public async Task Simplify_NaNEquality_ReturnsFalse()
    {
        // Before: NaN == NaN
        // After: false
        IrExpression expression = Equal(IrF64Literal.FromValue(double.NaN), IrF64Literal.FromValue(double.NaN));

        await AssertOptimizedAsync(expression, Bool(false));
    }

    [Fact]
    public async Task Simplify_NestedAddWithLeftConstant_CombinesConstants()
    {
        // Before: (2U + x) + 3U
        // After: x + 5U
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = Add(Add(U32(2), parameter), U32(3));

        await AssertOptimizedAsync(expression, Add(parameter, U32(5)));
    }

    [Fact]
    public async Task Simplify_NestedMultiplyWithLeftConstant_CombinesConstants()
    {
        // Before: (2U * x) * 3U
        // After: x * 6U
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = Multiply(Multiply(U32(2), parameter), U32(3));

        await AssertOptimizedAsync(expression, Multiply(parameter, U32(6)));
    }

    [Fact]
    public async Task Simplify_NestedSubtract_CombinesConstants()
    {
        // Before: (x - 2U) - 3U
        // After: x - 5U
        IrVariableExpression parameter = Read(new IrVariableId(0, IrType.U32));
        IrExpression expression = Subtract(Subtract(parameter, U32(2)), U32(3));

        await AssertOptimizedAsync(expression, Subtract(parameter, U32(5)));
    }

    [Fact]
    public async Task Simplify_NotFalse_ReturnsTrue()
    {
        // Before: !false
        // After: true
        IrExpression expression = Not(Bool(false));

        await AssertOptimizedAsync(expression, Bool(true));
    }

    [Fact]
    public async Task Simplify_NotTrue_ReturnsFalse()
    {
        // Before: !true
        // After: false
        IrExpression expression = Not(Bool(true));

        await AssertOptimizedAsync(expression, Bool(false));
    }
}