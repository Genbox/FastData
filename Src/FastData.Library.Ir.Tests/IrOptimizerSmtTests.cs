using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

// Z3 AST wrappers share the short-lived native context; contexts and solvers are disposed explicitly.
#pragma warning disable IDISP001, IDISP003, IDISP004

public sealed class IrOptimizerSmtTests
{
    public static TheoryData<IrTypeKind> IntegerTypes => new TheoryData<IrTypeKind>
    {
        IrTypeKind.I8,
        IrTypeKind.U8,
        IrTypeKind.I16,
        IrTypeKind.U16,
        IrTypeKind.I32,
        IrTypeKind.U32,
        IrTypeKind.I64,
        IrTypeKind.U64
    };

    public static TheoryData<IrTypeKind, IrTypeKind> ConversionTypes
    {
        get
        {
            TheoryData<IrTypeKind, IrTypeKind> data = new TheoryData<IrTypeKind, IrTypeKind>();
            IrTypeKind[] kinds = [IrTypeKind.I8, IrTypeKind.U8, IrTypeKind.I16, IrTypeKind.U16, IrTypeKind.I32, IrTypeKind.U32, IrTypeKind.I64, IrTypeKind.U64];

            foreach (IrTypeKind source in kinds)
            {
                foreach (IrTypeKind target in kinds)
                    data.Add(source, target);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(IntegerTypes))]
    public void IntegerRewritesPreserveValuesAndTraps(IrTypeKind kind)
    {
        IrType type = TypeOf(kind);
        IrExpression x = Read(new IrVariableId(0, type));
        IrExpression y = Read(new IrVariableId(1, type));
        IrLiteral zero = IntegerBits(type, 0);
        IrLiteral one = IntegerBits(type, 1);
        IrLiteral three = IntegerBits(type, 3);
        IrLiteral all = IntegerBits(type, ulong.MaxValue);
        IrExpression[] expressions =
        [
            Add(zero, x), Subtract(x, zero), Subtract(x, x), Subtract(all, x),
            Multiply(x, one), Multiply(x, zero), Multiply(x, all),
            And(x, all), And(x, x), And(x, zero), Or(x, zero), Or(x, x), Or(x, all),
            Xor(x, zero), Xor(x, x), Xor(Xor(x, y), y), Xor(x, Xor(y, x)),
            Equal(x, x), NotEqual(x, x), Less(x, x), GreaterOrEqual(x, x),
            Add(Add(x, three), one), Subtract(Subtract(x, three), one), Multiply(Multiply(x, three), three),
            Multiply(Add(x, y), zero), Equal(Add(x, y), Add(y, x)),
            Less(And(x, three), IntegerBits(type, 4))
        ];

        foreach (IrExpression expression in expressions)
            IrSmtVerifier.AssertEquivalent(expression, IrOptimizer.Simplify(expression));

        if (type.IsUnsignedIntegral)
        {
            IrExpression count = Read(new IrVariableId(2, IrType.I32));
            IrExpression bounded = Convert(IrType.I32, Mod(y, IntegerBits(type, (ulong)type.BitWidth)));
            IrExpression[] unsigned =
            [
                Divide(x, one), Mod(x, one), Multiply(Divide(x, y), zero),
                ShiftLeft(x, I32(0)), ShiftRight(x, I32(0)), ShiftLeft(zero, count), ShiftRight(zero, count),
                ShiftLeft(zero, bounded), ShiftRight(zero, bounded)
            ];

            foreach (IrExpression expression in unsigned)
                IrSmtVerifier.AssertEquivalent(expression, IrOptimizer.Simplify(expression));
        }
    }

    [Theory]
    [MemberData(nameof(ConversionTypes))]
    public void IntegralConversionsPreserveBitsAndRanges(IrTypeKind sourceKind, IrTypeKind targetKind)
    {
        IrType source = TypeOf(sourceKind);
        IrType target = TypeOf(targetKind);
        IrExpression x = Read(new IrVariableId(0, source));
        IrExpression converted = Convert(target, x);
        IrExpression roundTrip = Convert(source, converted);
        IrSmtVerifier.AssertEquivalent(converted, IrOptimizer.Simplify(converted));
        IrSmtVerifier.AssertEquivalent(roundTrip, IrOptimizer.Simplify(roundTrip));
        IrSmtVerifier.AssertRangeSound(converted);
        IrSmtVerifier.AssertRangeSound(Convert(target, And(x, IntegerBits(source, 7))));

        // Check the independent encoding against concrete interpreter outcomes at sign and width boundaries.
        ulong sign = 1UL << (source.BitWidth - 1);

        foreach (ulong bits in new[] { 0UL, 1UL, sign - 1, sign, ulong.MaxValue })
            AssertMatchesInterpreter(Convert(target, IntegerBits(source, bits)));
    }

    [Theory]
    [MemberData(nameof(IntegerTypes))]
    public void InferredRangesContainEverySuccessfulValue(IrTypeKind kind)
    {
        IrType type = TypeOf(kind);
        IrExpression x = Read(new IrVariableId(0, type));
        IrExpression y = Read(new IrVariableId(1, type));
        IrLiteral zero = IntegerBits(type, 0);
        IrLiteral one = IntegerBits(type, 1);
        IrLiteral three = IntegerBits(type, 3);
        IrExpression a = And(x, three);
        IrExpression b = And(y, IntegerBits(type, 7));
        IrExpression[] expressions =
        [
            x, zero, IntegerBits(type, ulong.MaxValue), And(x, y), And(x, IntegerBits(type, 15)),
            Add(x, one), Add(a, b), Subtract(a, b), Subtract(zero, a),
            Multiply(a, b), Multiply(x, one), Or(a, b), Xor(a, b), Or(x, y), Xor(x, y)
        ];

        foreach (IrExpression expression in expressions)
            IrSmtVerifier.AssertRangeSound(expression);

        if (type.IsUnsignedIntegral)
        {
            IrExpression count = Convert(IrType.I32, And(y, three));
            IrExpression[] unsigned =
            [
                Divide(x, y), Divide(a, Add(b, one)), Mod(x, y), Mod(x, IntegerBits(type, 17)),
                ShiftLeft(a, count), ShiftRight(x, count), ShiftLeft(x, I32(type.BitWidth - 1)),
                ShiftRight(x, I32(type.BitWidth - 1)), ShiftLeft(a, Read(new IrVariableId(2, IrType.I32)))
            ];

            foreach (IrExpression expression in unsigned)
                IrSmtVerifier.AssertRangeSound(expression);
        }
    }

    [Fact]
    public void ShortCircuitRewritesPreserveConditionalFailures()
    {
        IrExpression x = Read(new IrVariableId(0, IrType.U32));
        IrExpression y = Read(new IrVariableId(1, IrType.U32));
        IrExpression condition = Read(new IrVariableId(2, IrType.Bool));
        IrExpression partial = Equal(Divide(x, y), U32(0));
        IrExpression[] expressions =
        [
            AndAlso(Bool(false), partial), OrElse(Bool(true), partial),
            AndAlso(partial, Bool(false)), OrElse(partial, Bool(true)),
            AndAlso(condition, OrElse(partial, Not(condition))),
            OrElse(condition, AndAlso(partial, Not(condition))),
            AndAlso(partial, partial), OrElse(partial, partial),
            AndAlso(AndAlso(condition, partial), condition)
        ];

        foreach (IrExpression expression in expressions)
            IrSmtVerifier.AssertEquivalent(expression, IrOptimizer.Simplify(expression));

        IrExpression zeroDivision = Divide(U32(1), U32(0));
        IrExpression failedComparison = Equal(zeroDivision, U32(0));

        foreach (bool input in new[] { false, true })
        {
            AssertMatchesInterpreter(AndAlso(Bool(input), failedComparison));
            AssertMatchesInterpreter(OrElse(Bool(input), failedComparison));
        }

        IrExpression invalidShift = ShiftLeft(U32(1), I32(32));
        AssertMatchesInterpreter(Add(invalidShift, zeroDivision));
        AssertMatchesInterpreter(Add(zeroDivision, invalidShift));
    }

    [Theory]
    [InlineData(IrCharacterKind.Ascii)]
    [InlineData(IrCharacterKind.Utf16CodeUnit)]
    public void CharacterConversionsPreserveUnitValuesAndFailures(IrCharacterKind kind)
    {
        IrType unit = IrType.UnitOf(kind);
        IrType character = IrType.Char(kind);
        IrExpression x = Read(new IrVariableId(0, unit));
        IrExpression c = Read(new IrVariableId(1, character));
        IrExpression[] expressions = [Convert(unit, Convert(character, x)), Convert(character, Convert(unit, c))];

        foreach (IrExpression expression in expressions)
            IrSmtVerifier.AssertEquivalent(expression, IrOptimizer.Simplify(expression));

        foreach (ulong bits in new[] { 0UL, 127UL, 128UL, 255UL })
            AssertMatchesInterpreter(Convert(character, IntegerBits(unit, bits)));
    }

    [Theory]
    [MemberData(nameof(IntegerTypes))]
    public void ScalarEncodingMatchesInterpreterOutcomes(IrTypeKind kind)
    {
        IrType type = TypeOf(kind);
        ulong sign = 1UL << (type.BitWidth - 1);
        IrLiteral[] inputs = [IntegerBits(type, 0), IntegerBits(type, 1), IntegerBits(type, sign - 1), IntegerBits(type, sign), IntegerBits(type, ulong.MaxValue)];
        BinaryOperation[] operations =
        [
            BinaryOperation.Add, BinaryOperation.Subtract, BinaryOperation.Multiply,
            BinaryOperation.And, BinaryOperation.Or, BinaryOperation.ExclusiveOr,
            BinaryOperation.Equal, BinaryOperation.NotEqual, BinaryOperation.LessThan,
            BinaryOperation.LessThanOrEqual, BinaryOperation.GreaterThan, BinaryOperation.GreaterThanOrEqual
        ];

        for (int i = 0; i < inputs.Length; i++)
        {
            foreach (BinaryOperation operation in operations)
                AssertMatchesInterpreter(Binary(operation, inputs[i], inputs[(i + 1) % inputs.Length]));

            if (type.IsUnsignedIntegral)
            {
                AssertMatchesInterpreter(Divide(inputs[i], inputs[(i + 1) % inputs.Length]));
                AssertMatchesInterpreter(Mod(inputs[i], inputs[(i + 1) % inputs.Length]));

                foreach (int count in new[] { -1, 0, type.BitWidth - 1, type.BitWidth, 256 })
                {
                    AssertMatchesInterpreter(ShiftLeft(inputs[i], I32(count)));
                    AssertMatchesInterpreter(ShiftRight(inputs[i], I32(count)));
                }
            }
        }
    }

    [Fact]
    public void CounterexamplesIdentifyIncorrectRewritesAndRanges()
    {
        IrExpression x = Read(new IrVariableId(0, IrType.U32));
        IrExpression y = Read(new IrVariableId(1, IrType.U32));
        IrExpression divided = Divide(x, y);
        (IrExpression Before, IrExpression After)[] differences =
        [
            (Add(x, U32(1)), x),
            (Multiply(divided, U32(0)), U32(0)),
            (AndAlso(Bool(false), Equal(divided, U32(0))), Equal(divided, U32(0))),
            (divided, ShiftLeft(x, Convert(IrType.I32, y))),
            (Add(Read(new IrVariableId(2, IrType.I8)), new IrI8Literal(1)), Read(new IrVariableId(2, IrType.I8)))
        ];

        foreach ((IrExpression before, IrExpression after) in differences)
        {
            IrSmtVerifier.Result result = IrSmtVerifier.CheckEquivalent(before, after);
            Assert.Equal(Status.SATISFIABLE, result.Status);
            Assert.Contains("SMT counterexample:", result.Diagnostic, StringComparison.Ordinal);
            Assert.Contains("trap:", result.Diagnostic, StringComparison.Ordinal);
        }

        IrSmtVerifier.Result unsignedRange = IrSmtVerifier.CheckRange(x, new IrValueRange(0, uint.MaxValue - 1));
        Assert.Equal(Status.SATISFIABLE, unsignedRange.Status);
        IrExpression signed = Read(new IrVariableId(0, IrType.I8));
        IrSmtVerifier.Result signedRange = IrSmtVerifier.CheckRange(signed, new IrValueRange(-127, 127));
        Assert.Equal(Status.SATISFIABLE, signedRange.Status);
    }

    private static void AssertMatchesInterpreter(IrExpression expression)
    {
        IrFunction function = new IrFunction("Evaluate", expression.Type, [], [], Block(Return(expression)));
        IrInterpreter interpreter = new IrInterpreter(new IrProgram([function]));
        IrLiteral? expected = null;
        int trap = 0;

        try
        {
            expected = interpreter.Invoke(new IrFunctionId(0, expression.Type));
        }
        catch (IrExecutionException) { trap = 1; }
        catch (DivideByZeroException) { trap = 2; }

        using Context context = new Context();
        IrSmtEncoder encoder = new IrSmtEncoder(context);
        IrSmtEncoder.Value actual = encoder.Encode(expression);
        using Solver solver = context.MkSolver();
        BoolExpr different = context.MkNot(context.MkEq(actual.Trap, context.MkInt(trap)));
        if (expected != null)
            different = context.MkOr(different, context.MkNot(context.MkEq(actual.Result, encoder.Encode(expected).Result)));

        solver.Assert(different);
        Assert.Equal(Status.UNSATISFIABLE, solver.Check());
    }

    private static IrType TypeOf(IrTypeKind kind) => IrType.Scalar(kind);
}