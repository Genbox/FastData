using Genbox.FastData.Generator.Lowering;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generator.DataStructures;

internal static class SingleValue<TKey, TValue>
{
    public static void Lower(LoweringContext<TKey, TValue> lowering, SingleValueContext<TKey, TValue> context)
    {
        IrLiteral key = IrClrConverter.FromValue(context.Key);
        lowering.AddValues(context.Values);
        lowering.Enumeration.AddCursor(1, _ => key, lowering.Builder.Values == null ? null : lowering.ValueAt);

        lowering.Body.AddRange([
            If(lowering.Builder.Keys.Equal(lowering.Key, key), Return(I32(0))),
            Return(I32(-1))
        ]);
    }
}