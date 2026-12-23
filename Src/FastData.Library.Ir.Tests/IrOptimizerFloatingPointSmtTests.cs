using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Optimization;
using Microsoft.Z3;

namespace Genbox.FastData.Library.Ir.Tests;

using static IrFactory;

public sealed class IrOptimizerFloatingPointSmtTests
{
    public static TheoryData<IrTypeKind, BinaryOperation> ComparisonCases
    {
        get
        {
            TheoryData<IrTypeKind, BinaryOperation> cases = new TheoryData<IrTypeKind, BinaryOperation>();
            BinaryOperation[] operations =
            [
                BinaryOperation.Equal, BinaryOperation.NotEqual, BinaryOperation.LessThan,
                BinaryOperation.LessThanOrEqual, BinaryOperation.GreaterThan, BinaryOperation.GreaterThanOrEqual
            ];

            foreach (IrTypeKind kind in new[] { IrTypeKind.F32, IrTypeKind.F64 })
            {
                foreach (BinaryOperation operation in operations)
                    cases.Add(kind, operation);
            }

            return cases;
        }
    }

    [Theory]
    [InlineData(IrTypeKind.F32, IrTypeKind.I32)]
    [InlineData(IrTypeKind.F32, IrTypeKind.U32)]
    [InlineData(IrTypeKind.F64, IrTypeKind.I64)]
    [InlineData(IrTypeKind.F64, IrTypeKind.U64)]
    public void Simplify_BitCastRoundTrips_PreservesEveryBit(IrTypeKind floatKind, IrTypeKind integerKind)
    {
        IrType floating = IrType.Scalar(floatKind);
        IrType integer = IrType.Scalar(integerKind);
        IrExpression f = Read(new IrVariableId(0, floating));
        IrExpression bits = Read(new IrVariableId(1, integer));
        IrExpression floatRoundTrip = BitCast(floating, BitCast(integer, f));
        IrExpression integerRoundTrip = BitCast(integer, BitCast(floating, bits));
        IrSmtVerifier.AssertEquivalent(floatRoundTrip, f);
        IrSmtVerifier.AssertEquivalent(integerRoundTrip, bits);
        IrSmtVerifier.AssertEquivalent(floatRoundTrip, IrOptimizer.Simplify(floatRoundTrip));
        IrSmtVerifier.AssertEquivalent(integerRoundTrip, IrOptimizer.Simplify(integerRoundTrip));
    }

    [Theory]
    [InlineData(IrTypeKind.F32)]
    [InlineData(IrTypeKind.F64)]
    public void Optimize_FloatingPointBoundedLoops_KeepsBitsAcrossBreakAndContinue(IrTypeKind kind)
    {
        IrType type = IrType.Scalar(kind);
        IrType integer = type == IrType.F32 ? IrType.U32 : IrType.U64;
        IrVariableId x = new IrVariableId(0, type);
        IrVariableId n = new IrVariableId(1, IrType.U32);
        IrVariableId current = new IrVariableId(2, type);
        IrVariableId i = new IrVariableId(3, IrType.U32);
        IrExpression flipped = BitCast(type, Xor(BitCast(integer, Read(current)), IntegerBits(integer, 1UL << (type.BitWidth - 1))));
        IrFunction before = new IrFunction("FlipSign", type, [new IrVariable("x", type), new IrVariable("n", IrType.U32)],
            [new IrVariable("current", type), new IrVariable("i", IrType.U32)],
            Block(Assign(current, Read(x)), Assign(i, U32(0)),
                While(Less(Read(i), And(Read(n), U32(3))), Assign(i, Add(Read(i), U32(1))),
                    If(Equal(Read(current), Literal(type, 0)), new IrBreakStatement()),
                    If(NotEqual(Read(current), Read(current)), new IrContinueStatement()), Assign(current, flipped)), Return(Read(current))));

        IrSmtVerifier.AssertBoundedEquivalent(before, IrOptimizer.Optimize(before), 3);
        IrProgram program = new IrProgram([before]);

        foreach (ulong bits in RepresentativeBits(type))
        {
            foreach (uint count in new[] { 0U, 1U, 3U })
                IrSmtVerifier.AssertMatchesInterpreter(program, new IrFunctionId(0, type), [Literal(type, bits), U32(count)], 3);
        }
    }

    [Theory]
    [MemberData(nameof(ComparisonCases))]
    public void Simplify_FloatingPointComparisons_PreservesAllOperandBitPatterns(IrTypeKind kind, BinaryOperation operation)
    {
        IrType type = IrType.Scalar(kind);
        IrExpression x = Read(new IrVariableId(0, type));
        IrExpression y = Read(new IrVariableId(1, type));
        IrExpression comparison = Binary(operation, x, y);
        IrExpression[] expressions =
        [
            comparison, Binary(operation, Literal(type, 0), x), Binary(operation, x, x),
            Not(comparison), AndAlso(comparison, comparison), OrElse(comparison, Not(comparison)),
            OrElse(Less(x, y), GreaterOrEqual(x, y)), AndAlso(LessOrEqual(x, y), GreaterOrEqual(x, y))
        ];

        foreach (IrExpression expression in expressions)
            IrSmtVerifier.AssertEquivalent(expression, IrOptimizer.Simplify(expression));
    }

    [Theory]
    [InlineData(IrTypeKind.F32, IrTypeKind.I32)]
    [InlineData(IrTypeKind.F32, IrTypeKind.U32)]
    [InlineData(IrTypeKind.F64, IrTypeKind.I64)]
    [InlineData(IrTypeKind.F64, IrTypeKind.U64)]
    public void Simplify_ConstantBitCasts_RetainsZeroSignsAndNaNPayloads(IrTypeKind floatKind, IrTypeKind integerKind)
    {
        IrType floating = IrType.Scalar(floatKind);
        IrType integer = IrType.Scalar(integerKind);

        foreach (ulong bits in RepresentativeBits(floating))
        {
            IrLiteral f = Literal(floating, bits);
            IrLiteral i = IntegerBits(integer, bits);
            IrExpression asInteger = BitCast(integer, f);
            IrExpression asFloating = BitCast(floating, i);
            IrSmtVerifier.AssertEquivalent(asInteger, i);
            IrSmtVerifier.AssertEquivalent(asFloating, f);
            IrSmtVerifier.AssertEquivalent(asInteger, IrOptimizer.Simplify(asInteger));
            IrSmtVerifier.AssertEquivalent(asFloating, IrOptimizer.Simplify(asFloating));
            AssertConcrete(asInteger);
            AssertConcrete(asFloating);
        }
    }

    [Theory]
    [InlineData(IrTypeKind.F32)]
    [InlineData(IrTypeKind.F64)]
    public void CheckEquivalent_NaNOrderingAndBitChanges_ReturnsCounterexample(IrTypeKind kind)
    {
        IrType type = IrType.Scalar(kind);
        IrType integer = type == IrType.F32 ? IrType.U32 : IrType.U64;
        IrExpression x = Read(new IrVariableId(0, type));
        IrExpression y = Read(new IrVariableId(1, type));
        ulong[] samples = RepresentativeBits(type);
        (IrExpression Before, IrExpression After)[] pairs =
        [
            (Equal(x, x), Bool(true)),
            (Not(Less(x, y)), GreaterOrEqual(x, y)),
            (OrElse(Less(x, y), GreaterOrEqual(x, y)), Bool(true)),
            (Equal(x, y), Equal(BitCast(integer, x), BitCast(integer, y))),
            (Literal(type, samples[0]), Literal(type, samples[1])),
            (Literal(type, samples[12]), Literal(type, samples[13])),
            (Literal(type, samples[13]), Literal(type, samples[14])),
            (Literal(type, samples[13]), Literal(type, samples[15]))
        ];

        foreach ((IrExpression before, IrExpression after) in pairs)
            Assert.Equal(Status.SATISFIABLE, IrSmtVerifier.CheckEquivalent(before, after).Status);

        // Although zero signs and NaN encodings are observable through casts, IEEE
        // comparisons equate both zeros and consider even identical NaN bits unequal.
        IrSmtVerifier.AssertEquivalent(Equal(Literal(type, samples[0]), Literal(type, samples[1])), Bool(true));
        IrSmtVerifier.AssertEquivalent(Equal(Literal(type, samples[13]), Literal(type, samples[13])), Bool(false));
    }

    [Theory]
    [InlineData(IrTypeKind.F32)]
    [InlineData(IrTypeKind.F64)]
    public void Optimize_FloatAssignmentsBranchesAndCalls_PreservesValues(IrTypeKind kind)
    {
        IrType type = IrType.Scalar(kind);
        IrType integer = type == IrType.F32 ? IrType.U32 : IrType.U64;
        IrProgramBuilder builder = new IrProgramBuilder();
        IrFunctionBuilder leaf = builder.Function("Identity", type);
        IrVariableId input = leaf.Parameter("input", type);
        leaf.Define(Block(Return(BitCast(type, BitCast(integer, Read(input))))));
        IrFunctionBuilder root = builder.Function("Select", type);
        IrVariableId x = root.Parameter("x", type);
        IrVariableId y = root.Parameter("y", type);
        IrVariableId choose = root.Parameter("choose", IrType.Bool);
        IrVariableId selected = root.Local("selected", type);
        root.Define(Block(Assign(selected, Read(x)), If(Read(choose), Assign(selected, Read(y))),
            If(Less(Read(selected), Literal(type, 0)), Return(Call(leaf.Id, Read(selected)))),
            If(NotEqual(Read(selected), Read(selected)), Return(BitCast(type, BitCast(integer, Read(selected))))), Return(Read(y))));

        IrProgram before = builder.Build();
        IrProgram after = IrOptimizer.Optimize(before);
        IrSmtVerifier.AssertEquivalent(before.Resolve(root.Id), after.Resolve(root.Id), before, after);
        ulong[] samples = RepresentativeBits(type);

        foreach (ulong bits in samples)
        {
            foreach (bool select in new[] { false, true })
                IrSmtVerifier.AssertMatchesInterpreter(before, root.Id, [Literal(type, bits), Literal(type, samples[14]), Bool(select)]);
        }
    }

    [Theory]
    [MemberData(nameof(ComparisonCases))]
    public void Simplify_IeeeComparisonsAtBoundaries_AgreesWithInterpreter(IrTypeKind kind, BinaryOperation operation)
    {
        IrType type = IrType.Scalar(kind);
        ulong[] samples = RepresentativeBits(type);

        // Compare each partition with both zeros, one, infinity, and quiet/signaling NaNs.
        int[] otherIndices = [0, 1, 6, 10, 12, 15];

        foreach (ulong bits in samples)
        {
            foreach (int index in otherIndices)
            {
                IrExpression expression = Binary(operation, Literal(type, bits), Literal(type, samples[index]));
                AssertConcrete(expression);
                IrSmtVerifier.AssertEquivalent(expression, IrOptimizer.Simplify(expression));
            }
        }
    }

    private static IrConversionExpression BitCast(IrType target, IrExpression operand) => new IrConversionExpression(target, ConversionKind.BitCast, operand);

    private static IrLiteral Literal(IrType type, ulong bits) => type == IrType.F32 ? new IrF32Literal((uint)bits) : new IrF64Literal(bits);

    private static void AssertConcrete(IrExpression expression)
    {
        IrFunction function = new IrFunction("Evaluate", expression.Type, [], [], Block(Return(expression)));
        IrSmtVerifier.AssertMatchesInterpreter(new IrProgram([function]), new IrFunctionId(0, expression.Type), []);
    }

    private static ulong[] RepresentativeBits(IrType type) => type == IrType.F32
        ?
        [
            0, 0x80000000, 1, 0x80000001, 0x007FFFFF, 0x00800000, 0x3F800000, 0xBF800000,
            0x7F7FFFFF, 0xFF7FFFFF, 0x7F800000, 0xFF800000, 0x7FC00001, 0x7FC12345, 0xFFC12345, 0x7F812345, 0xFF812345
        ]
        :
        [
            0, 0x8000000000000000, 1, 0x8000000000000001, 0x000FFFFFFFFFFFFF, 0x0010000000000000, 0x3FF0000000000000, 0xBFF0000000000000,
            0x7FEFFFFFFFFFFFFF, 0xFFEFFFFFFFFFFFFF, 0x7FF0000000000000, 0xFFF0000000000000, 0x7FF8000000000001, 0x7FF8123456789ABC, 0xFFF8123456789ABC,
            0x7FF0123456789ABC, 0xFFF0123456789ABC
        ];
}