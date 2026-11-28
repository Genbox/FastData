using Genbox.FastData.Generator.Lowering;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;

namespace Genbox.FastData.Generator.DataStructures;

internal static class BitSet<TKey, TValue>
{
    public static void Lower(LoweringContext<TKey, TValue> lowering, BitSetContext<TValue> context)
    {
        NumericGeneratorConfig numeric = (NumericGeneratorConfig)lowering.Config;
        TKey min = (TKey)numeric.Constants.MinValue;
        ulong span = unchecked(ToUnsigned((TKey)numeric.Constants.MaxValue) - ToUnsigned(min));
        bool singleWord = context.BitSet.Length == 1;
        IrExpression? bits = null;
        if (context.HasOccupancy)
        {
            IrLiteral words = IrClrConverter.FromValue(context.BitSet);
            bits = singleWord ? words : Read(lowering.Builder.Program.AddData("bitset", words));
        }

        lowering.AddValues(context.Values, !context.HasOccupancy);

        IrExpression BitIsSet(IrExpression bit)
        {
            IrExpression withinWord = And(bit, U64(63));
            // A one-word array covers the low six bits. Encode that bound even for raw cursor calls.
            IrExpression wordIndex = Int(ShiftRight(singleWord ? withinWord : bit, I32(6)));
            IrExpression word = Index(bits!, wordIndex);
            return NotEqual(And(word, ShiftLeft(U64(1), Int(withinWord))), U64(0));
        }

        // Positions are key offsets from the minimum key.
        IrFunctionId next = lowering.Enumeration.AddNext((long)span, bits == null ? null : p => BitIsSet(Convert(IrType.U64, p)));
        IrLiteral minimum = IrClrConverter.FromValue(min);
        lowering.Enumeration.AddEnumeration(next, p => Convert(lowering.KeyType,
                Add(Convert(IrType.U64, minimum), Convert(IrType.U64, p))),
            lowering.Builder.Values == null ? null : p => lowering.ValueAt(Convert(IrType.I32, p)));

        IrVariableId offset = lowering.Builder.FindLocal("offset", IrType.U64);

        // The structure's mandatory exits have already rejected keys outside the stored range.
        lowering.Body.Add(Assign(offset, Subtract(Convert(IrType.U64, lowering.Key), Convert(IrType.U64, minimum))));
        if (bits != null)
            lowering.Body.Add(If(Not(BitIsSet(Read(offset))), Return(I32(-1))));

        lowering.Body.Add(Return(Convert(IrType.I32, Read(offset))));
    }
}