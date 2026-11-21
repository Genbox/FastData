using Genbox.FastData.Generator.Lowering;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generator.DataStructures;

internal static class BinarySearchInterpolation<TKey, TValue>
{
    public static void Lower(LoweringContext<TKey, TValue> lowering, BinarySearchInterpolationContext<TKey, TValue> context)
    {
        TKey[] keys = GetArray(context.Keys);
        IrDataId data = lowering.ArrayLookup(keys, context.Values);
        ulong range = context.CoordinateRange;
        int shift = NumericPrediction.Shift(range);
        IrVariableId low = lowering.Builder.FindLocal("low", IrType.I32);
        IrVariableId high = lowering.Builder.FindLocal("high", IrType.I32);
        IrVariableId index = lowering.Builder.FindLocal("index", IrType.I32);
        IrVariableId normalized = lowering.Builder.FindLocal("normalizedRange", IrType.U64);
        IrVariableId reciprocal = lowering.Builder.FindLocal("reciprocal", IrType.U64);
        IrVariableId offset = lowering.Builder.FindLocal("offset", IrType.U64);

        IrExpression At(IrVariableId i) => Index(Read(data), Read(i));

        IrStatement Narrow() => IfElse(Less(At(index), lowering.Key),
            Block(Assign(low, Add(Read(index), I32(1)))),
            Block(Assign(high, Subtract(Read(index), I32(1)))));

        lowering.Body.Add(Assign(low, I32(0)));
        lowering.Body.Add(Assign(high, I32(keys.Length - 1)));

        if (range != 0)
        {
            ulong firstReciprocal = (((ulong)(keys.Length - 1) << 32) / (range >> shift)) + 1;
            lowering.Body.Add(If(Not(AndAlso(GreaterOrEqual(lowering.Key, At(low)), LessOrEqual(lowering.Key, At(high)))), Return(I32(-1))));
            lowering.Body.Add(Assign(offset,
                lowering.MultiplyHigh(ShiftLeft(Subtract(lowering.Builder.Keys.Coordinate(lowering.Key), U64(context.MinimumCoordinate)), I32(32 - shift)),
                    U64(firstReciprocal))));

            lowering.Body.Add(Assign(index, Read(high)));
            lowering.Body.Add(If(LessOrEqual(Read(offset), Unsigned(Read(high))), Assign(index, Int(Read(offset)))));
            lowering.Body.Add(If(Equal(At(index), lowering.Key), Return(Read(index))));
            lowering.Body.Add(Narrow());
        }

        lowering.Body.Add(While(AndAlso(LessOrEqual(Read(low), Read(high)), AndAlso(GreaterOrEqual(lowering.Key, At(low)), LessOrEqual(lowering.Key, At(high)))),
            If(Equal(At(low), At(high)), Return(Read(low))),
            Assign(normalized, ShiftRight(Subtract(lowering.Builder.Keys.Coordinate(At(high)), lowering.Builder.Keys.Coordinate(At(low))), I32(shift))),
            IfElse(Less(Read(normalized), Unsigned(Subtract(Read(high), Read(low)))),
                Block(Assign(index, Add(Read(low), HalveNonNegative(Subtract(Read(high), Read(low)))))),
                Block(Assign(reciprocal, Add(Divide(ShiftLeft(Unsigned(Subtract(Read(high), Read(low))), I32(32)), Read(normalized)), U64(1))),
                    Assign(offset,
                        lowering.MultiplyHigh(ShiftLeft(Subtract(lowering.Builder.Keys.Coordinate(lowering.Key), lowering.Builder.Keys.Coordinate(At(low))), I32(32 - shift)),
                            Read(reciprocal))),
                    Assign(index, Read(high)),
                    If(LessOrEqual(Read(offset), Unsigned(Subtract(Read(high), Read(low)))),
                        Assign(index, Add(Read(low), Int(Read(offset))))))),
            If(Equal(At(index), lowering.Key), Return(Read(index))),
            Narrow()));

        lowering.Body.Add(Return(I32(-1)));
    }
}