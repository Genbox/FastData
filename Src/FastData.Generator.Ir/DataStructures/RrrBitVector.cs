using Genbox.FastData.Generator.Ir.Lowering;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Generator.Ir.DataStructures;

internal static class RrrBitVector<TKey, TValue>
{
    public static IReadOnlyList<IrStatement> Lower(LoweringContext<TKey, TValue> lowering, RrrBitVectorContext context)
    {
        IrVariableId normalized = lowering.Builder.FindLocal("normalized", IrType.U64);
        IrVariableId block = lowering.Builder.FindLocal("block", IrType.I32);
        IrExpression mapped = Unsigned(lowering.Key);

        if (lowering.KeyType.IsSignedIntegral)
        {
            ulong mask = lowering.KeyType.BitWidth == 64 ? ulong.MaxValue : (1UL << lowering.KeyType.BitWidth) - 1;
            mapped = Xor(And(mapped, U64(mask)), U64(1UL << (lowering.KeyType.BitWidth - 1)));
        }

        List<IrStatement> statements =
        [
            Assign(normalized, Subtract(mapped, U64(context.MinValue))),
            If(Greater(Read(normalized), U64(context.MaxValue - context.MinValue)), Return(I32(-1)))
        ];

        if (context.IsSparse)
        {
            IrDataId indices = lowering.Storage.Unsigned("blockIndices", context.BlockIndices);
            IrVariableId blockId = lowering.Builder.FindLocal("blockId", IrType.U64);
            statements.Add(Assign(blockId, Divide(Read(normalized), U64((ulong)context.BlockSize))));
            statements.AddRange(LowerBound(lowering.Builder.FindLocal, block, context.BlockIndices.Length,
                index => Less(Unsigned(Index(Read(indices), index)), Read(blockId))));
            statements.Add(If(GreaterOrEqual(Read(block), I32(context.BlockIndices.Length)), Return(I32(-1))));
            statements.Add(If(NotEqual(Unsigned(Index(Read(indices), Read(block))), Read(blockId)), Return(I32(-1))));
        }
        else
            statements.Add(Assign(block, Int(Divide(Read(normalized), U64((ulong)context.BlockSize)))));

        if (context.UsesRawMasks)
        {
            IrDataId masks = lowering.Builder.Program.AddData("masks", IrClrConverter.FromValue(context.Masks));
            IrExpression targetBit = Int(Mod(Read(normalized), U64((ulong)context.BlockSize)));
            IrExpression bitMask = Binary(BinaryOperation.ShiftLeft, U64(1), targetBit);
            statements.Add(If(NotEqual(And(Unsigned(Index(Read(masks), Read(block))), bitMask), U64(0)), Return(I32(0))));
            statements.Add(Return(I32(-1)));
            return statements;
        }

        IrDataId classes = lowering.Builder.Program.AddData("classes", IrClrConverter.FromValue(context.Classes));
        IrDataId offsets = lowering.Storage.Unsigned("offsets", context.Offsets);

        // RRR blocks use combinatorial ranks. Precompute the small binomial table once during generation.
        int width = context.BlockSize + 1;
        uint[] combinations = new uint[width * width];

        for (int n = 0; n < width; n++)
        {
            combinations[n * width] = 1;
            combinations[(n * width) + n] = 1;
            for (int k = 1; k < n; k++)
                combinations[(n * width) + k] = combinations[(((n - 1) * width) + k) - 1] + combinations[((n - 1) * width) + k];
        }

        IrDataId binomial = lowering.Builder.Program.AddData("binomial", IrClrConverter.FromValue(combinations));
        IrVariableId target = lowering.Builder.FindLocal("target", IrType.I32);
        IrVariableId remaining = lowering.Builder.FindLocal("remaining", IrType.I32);
        IrVariableId rank = lowering.Builder.FindLocal("rank", IrType.U32);
        IrVariableId bit = lowering.Builder.FindLocal("bit", IrType.I32);
        IrVariableId combination = lowering.Builder.FindLocal("combination", IrType.U32);
        statements.AddRange([
            Assign(target, Int(Mod(Read(normalized), U64((ulong)context.BlockSize)))),
            Assign(remaining, Int(Index(Read(classes), Read(block)))),
            Assign(rank, Convert(IrType.U32, Index(Read(offsets), Read(block)))),
            Assign(bit, I32(context.BlockSize - 1)),
            While(GreaterOrEqual(Read(bit), Read(target)),
                If(Equal(Read(remaining), I32(0)), Return(I32(-1))),
                Assign(combination, Index(Read(binomial), Add(Multiply(Read(bit), I32(width)), Read(remaining)))),
                IfElse(GreaterOrEqual(Read(rank), Read(combination)),
                    Block(Assign(rank, Subtract(Read(rank), Read(combination))),
                        Assign(remaining, Subtract(Read(remaining), I32(1))),
                        If(Equal(Read(bit), Read(target)), Return(I32(0)))),
                    Block(If(Equal(Read(bit), Read(target)), Return(I32(-1))))),
                Assign(bit, Subtract(Read(bit), I32(1)))),
            Return(I32(-1))
        ]);
        return statements;
    }
}