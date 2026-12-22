using Genbox.FastData.Generator.Lowering;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generator.DataStructures;

internal static class Array<TKey, TValue>
{
    private const int BlockSize = 4;

    public static (IrBlock Body, IrVariableId LastLocal)? Lower(LoweringContext<TKey, TValue> lowering, ReadOnlyMemory<TKey> keyMemory, ReadOnlyMemory<TValue> values)
    {
        TKey[] keys = GetArray(keyMemory);
        IrDataId data = lowering.ArrayLookup(keys, values);

        IrStatement Match(IrExpression position) => If(lowering.Builder.Keys.Equal(Index(Read(data), position), lowering.Key), Return(position));

        IrVariableId index = lowering.Builder.FindLocal("i", IrType.I32);
        IrExpression current = Read(index);
        lowering.Body.Add(Assign(index, I32(0)));

        int prefixLength = lowering.Body.Count;
        lowering.Body.Add(While(Less(current, I32(keys.Length)), Match(current), Increment(index)));
        IrStatement miss = Return(I32(-1));
        lowering.Body.Add(miss);

        if (!lowering.KeyType.IsIntegral || keys.Length <= 2 * BlockSize)
            return null;

        int grouped = (keys.Length / BlockSize) * BlockSize;
        List<IrStatement> body = new List<IrStatement>(lowering.Body.Take(prefixLength))
        {
            While(Less(current, I32(grouped)),
                Match(current),
                Match(Add(current, I32(1))),
                Match(Add(current, I32(2))),
                Match(Add(current, I32(3))),
                Assign(index, Add(current, I32(BlockSize))))
        };

        for (int i = grouped; i < keys.Length; i++)
            body.Add(Match(I32(i)));

        body.Add(miss);
        return (new IrBlock(body.ToArray()), index);
    }
}