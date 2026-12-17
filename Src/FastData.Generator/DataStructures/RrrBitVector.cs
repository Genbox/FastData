using Genbox.FastData.Generator.Lowering;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generator.DataStructures;

internal static class RrrBitVector<TKey, TValue>
{
    private const int BlockSize = RrrBitVectorContext.BlockSize;
    private const int ClassBits = RrrBitVectorContext.ClassBits;
    private const int BlocksPerSuperblock = RrrBitVectorContext.BlocksPerSuperblock;
    private const ulong ClassMask = (1UL << ClassBits) - 1;

    public static void Lower(LoweringContext<TKey, TValue> lowering, RrrBitVectorContext context)
    {
        IrVariableId normalized = lowering.Builder.FindLocal("normalized", IrType.U64);
        IrVariableId slot = lowering.Builder.FindLocal("slot", IrType.I32);
        IrExpression mapped = Unsigned(lowering.Key);

        if (lowering.KeyType.IsSignedIntegral)
        {
            ulong mask = lowering.KeyType.BitWidth == 64 ? ulong.MaxValue : (1UL << lowering.KeyType.BitWidth) - 1;
            mapped = Xor(And(mapped, U64(mask)), U64(1UL << (lowering.KeyType.BitWidth - 1)));
        }

        // The structure's mandatory exits have already rejected keys outside the stored range.
        lowering.Body.Add(Assign(normalized, Subtract(mapped, U64(context.MinValue))));

        // A slot holds the mask of one block, or the classes of one superblock.
        ulong slotSize = context.UsesMasks ? BlockSize : (ulong)BlockSize * BlocksPerSuperblock;

        if (context.IsSparse)
        {
            IrDataId indices = lowering.Storage.Unsigned(context.UsesMasks ? "blockIndices" : "superblockIndices", context.SparseIndices);
            IrVariableId slotId = lowering.Builder.FindLocal("slotId", IrType.U64);
            lowering.Body.Add(Assign(slotId, Divide(Read(normalized), U64(slotSize))));
            LowerBound(lowering.Builder.FindLocal, slot, context.SparseIndices.Length,
                index => Less(Unsigned(Index(Read(indices), index)), Read(slotId)), lowering.Body);

            lowering.Body.Add(If(GreaterOrEqual(Read(slot), I32(context.SparseIndices.Length)), Return(I32(-1))));
            lowering.Body.Add(If(NotEqual(Unsigned(Index(Read(indices), Read(slot))), Read(slotId)), Return(I32(-1))));
        }
        else
            lowering.Body.Add(Assign(slot, Int(Divide(Read(normalized), U64(slotSize)))));

        if (context.UsesMasks)
        {
            IrDataId masks = lowering.Builder.Program.AddData("masks", IrClrConverter.FromValue(context.Masks));
            IrExpression bitOfKey = ShiftRight(Unsigned(Index(Read(masks), Read(slot))), Int(Mod(Read(normalized), U64(BlockSize))));
            lowering.Body.Add(If(NotEqual(And(bitOfKey, U64(1)), U64(0)), Return(I32(0))));
            lowering.Body.Add(Return(I32(-1)));
            return;
        }

        IrDataId classes = lowering.Builder.Program.AddData("classes", IrClrConverter.FromValue(context.Classes));
        IrVariableId within = lowering.Builder.FindLocal("within", IrType.U32);
        IrVariableId block = lowering.Builder.FindLocal("block", IrType.I32);
        IrVariableId classWord = lowering.Builder.FindLocal("classWord", IrType.U64);
        IrVariableId remaining = lowering.Builder.FindLocal("remaining", IrType.I32);

        // The class is the block's popcount, so an empty or a full block answers without its offset.
        lowering.Body.AddRange([
            Assign(within, Convert(IrType.U32, Mod(Read(normalized), U64(slotSize)))),
            Assign(block, Int(Divide(Read(within), U32(BlockSize)))),
            Assign(classWord, Index(Read(classes), Read(slot))),
            Assign(remaining, Int(And(ShiftRight(Read(classWord), Multiply(Read(block), I32(ClassBits))), U64(ClassMask)))),
            If(Equal(Read(remaining), I32(0)), Return(I32(-1))),
            If(Equal(Read(remaining), I32(BlockSize)), Return(I32(0)))
        ]);

        IrDataId pointers = lowering.Storage.Unsigned("pointers", context.Pointers);
        IrDataId offsets = lowering.Builder.Program.AddData("offsets", IrClrConverter.FromValue(context.Offsets));
        IrDataId binomial = lowering.Builder.Program.AddData("binomial", IrClrConverter.FromValue(context.Binomials));
        IrVariableId position = lowering.Builder.FindLocal("position", IrType.U64);
        IrVariableId width = lowering.Builder.FindLocal("width", IrType.I32);
        IrVariableId word = lowering.Builder.FindLocal("word", IrType.I32);
        IrVariableId shift = lowering.Builder.FindLocal("shift", IrType.I32);
        IrVariableId rank = lowering.Builder.FindLocal("rank", IrType.U64);
        IrVariableId target = lowering.Builder.FindLocal("target", IrType.I32);
        IrVariableId bit = lowering.Builder.FindLocal("bit", IrType.I32);
        IrVariableId combination = lowering.Builder.FindLocal("combination", IrType.U64);

        static IrExpression WidthOf(IrExpression blockClass) => And(ShiftRight(U64(RrrBitVectorContext.OffsetWidths), Multiply(blockClass, I32(ClassBits))), U64(ClassMask));

        lowering.Body.AddRange([
            // The pointer locates the superblock's first offset. Skip the offsets of the blocks before this one.
            Assign(position, Unsigned(Index(Read(pointers), Read(slot)))),
            While(Greater(Read(block), I32(0)),
                Assign(position, Add(Read(position), WidthOf(Int(And(Read(classWord), U64(ClassMask)))))),
                Assign(classWord, ShiftRight(Read(classWord), I32(ClassBits))),
                Assign(block, Subtract(Read(block), I32(1)))),

            // Offsets are packed back to back, so one can span two words.
            Assign(width, Int(WidthOf(Read(remaining)))),
            Assign(word, Int(ShiftRight(Read(position), I32(6)))),
            Assign(shift, Int(And(Read(position), U64(63)))),
            Assign(rank, ShiftRight(Index(Read(offsets), Read(word)), Read(shift))),
            If(Greater(Add(Read(shift), Read(width)), I32(64)),
                Assign(rank, Or(Read(rank), ShiftLeft(Index(Read(offsets), Add(Read(word), I32(1))), Subtract(I32(64), Read(shift)))))),
            Assign(rank, And(Read(rank), Subtract(ShiftLeft(U64(1), Read(width)), U64(1)))),

            // The offset is the block's rank among the masks of its class. Walking down from the highest bit, a bit is set
            // when the rank is at least the number of masks that leave it clear.
            Assign(target, Int(Mod(Read(within), U32(BlockSize)))),
            Assign(bit, I32(BlockSize - 1)),
            While(GreaterOrEqual(Read(bit), Read(target)),
                If(Equal(Read(remaining), I32(0)), Return(I32(-1))),
                Assign(combination, Unsigned(Index(Read(binomial), Add(Multiply(Read(bit), I32(BlockSize + 1)), Read(remaining))))),
                IfElse(GreaterOrEqual(Read(rank), Read(combination)),
                    Block(If(Equal(Read(bit), Read(target)), Return(I32(0))),
                        Assign(rank, Subtract(Read(rank), Read(combination))),
                        Assign(remaining, Subtract(Read(remaining), I32(1)))),
                    Block(If(Equal(Read(bit), Read(target)), Return(I32(-1))))),
                Assign(bit, Subtract(Read(bit), I32(1)))),
            Return(I32(-1))
        ]);
    }
}