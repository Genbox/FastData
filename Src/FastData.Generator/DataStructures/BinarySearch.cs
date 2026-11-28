using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Lowering;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generator.DataStructures;

internal static class BinarySearch<TKey, TValue>
{
    public static (IrBlock Body, IrVariableId LastLocal)? Lower(LoweringContext<TKey, TValue> lowering, BinarySearchContext<TKey, TValue> context)
    {
        TKey[] keys = GetArray(context.Keys);
        ReadOnlyMemory<TValue> valueMemory = context.Values;

        if (lowering.Builder.Keys.FoldFunctionId != null && lowering.Config is StringGeneratorConfig { Encoding: not GeneratorEncoding.Utf8Bytes })
        {
            // Only Utf8Bytes frontends sort with the lowercase ASCII fold. The others use OrdinalIgnoreCase, which orders uppercase ASCII
            // and places punctuation differently, so the keys are re-sorted to match the IR fold.
            string[] folded = keys.Select(key => FoldAscii((string)(object)key!)).ToArray();
            int[] order = Enumerable.Range(0, keys.Length).ToArray();
            Array.Sort(folded, order, StringComparer.Ordinal);
            keys = order.Select(index => keys[index]).ToArray();

            if (!valueMemory.IsEmpty)
            {
                TValue[] values = GetArray(valueMemory);
                valueMemory = order.Select(index => values[index]).ToArray();
            }
        }

        IrDataId data = lowering.ArrayLookup(keys, valueMemory);

        // Only a folded comparison needs the comparison helper; plain keys order with the core operators.

        IrExpression KeyAt(IrExpression index) => Index(Read(data), index);

        IrExpression Before(IrExpression index) => lowering.Builder.Keys.FoldFunctionId != null
            ? Less(lowering.Builder.Keys.Compare(KeyAt(index), lowering.Key), I32(0))
            : Less(KeyAt(index), lowering.Key);

        IrVariableId low = lowering.Builder.FindLocal("low", IrType.I32);
        int prefixLength = lowering.Body.Count;
        LowerBound(lowering.Builder.FindLocal, low, keys.Length, Before, lowering.Body);
        lowering.Body.Add(If(AndAlso(Less(Read(low), I32(keys.Length)), lowering.Builder.Keys.Equal(KeyAt(Read(low)), lowering.Key)), Return(Read(low))));
        lowering.Body.Add(Return(I32(-1)));

        if (!lowering.KeyType.IsIntegral || keys.Length == 0 || (!context.SortedByFrontend && !IsSorted(keys)))
            return null;

        List<IrStatement> specialized = new List<IrStatement>(lowering.Body.Take(prefixLength));
        IrExpression start = Read(low);
        specialized.Add(Assign(low, I32(0)));
        for (int remaining = keys.Length; remaining > 1;)
        {
            int half = remaining / 2;
            IrExpression pivot = KeyAt(Add(start, I32(half - 1)));
            if (lowering.KeyType.BitWidth <= 32)
            {
                // The widened difference fits I64 for signed and unsigned 32-bit keys.
                IrExpression difference = Subtract(Convert(IrType.I64, pivot), Convert(IrType.I64, lowering.Key));
                IrExpression advance = Int(ShiftRight(Convert(IrType.U64, difference), I32(63)));
                specialized.Add(Assign(low, Add(start, Multiply(advance, I32(half)))));
            }
            else
                specialized.Add(If(Less(pivot, lowering.Key), Assign(low, Add(start, I32(half)))));

            remaining -= half;
        }

        specialized.Add(If(Equal(KeyAt(start), lowering.Key), Return(start)));
        specialized.Add(Return(I32(-1)));
        return (new IrBlock(specialized.ToArray()), low);
    }

    private static bool IsSorted(TKey[] keys)
    {
        for (int i = 1; i < keys.Length; i++)
        {
            if (Comparer<TKey>.Default.Compare(keys[i - 1], keys[i]) > 0)
                return false;
        }

        return true;
    }

    private static string FoldAscii(string value)
    {
        char[] characters = value.ToCharArray();

        for (int i = 0; i < characters.Length; i++)
        {
            if (characters[i] is >= 'A' and <= 'Z')
                characters[i] = (char)(characters[i] + ('a' - 'A'));
        }

        return new string(characters);
    }
}