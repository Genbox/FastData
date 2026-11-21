using Genbox.FastData.Generator.Lowering;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Library.Ir.Model;

namespace Genbox.FastData.Generator.DataStructures;

internal static class KeyLengthBuckets<TKey, TValue>
{
    public static void Lower(LoweringContext<TKey, TValue> lowering, KeyLengthBucketsContext<TKey, TValue> context)
    {
        IrDataId keys = lowering.ArrayLookup(context.Keys, context.Values);
        IrDataId starts = lowering.Storage.Unsigned("bucketStarts", context.BucketStarts);
        IrVariableId bucket = lowering.Builder.FindLocal("bucket", IrType.I32);
        IrVariableId index = lowering.Builder.FindLocal("index", IrType.I32);
        IrVariableId end = lowering.Builder.FindLocal("end", IrType.I32);

        // Mandatory length exits guard both bucket offset reads.
        lowering.Body.AddRange([
            Assign(bucket, Subtract(lowering.Builder.Text.Length(lowering.Key), I32(context.MinLength))),
            Assign(index, Int(Index(Read(starts), Read(bucket)))),
            Assign(end, Int(Index(Read(starts), Add(Read(bucket), I32(1))))),
            While(Less(Read(index), Read(end)),
                If(lowering.Builder.Keys.Equal(Index(Read(keys), Read(index)), lowering.Key), Return(Read(index))),
                Increment(index)),
            Return(I32(-1))
        ]);
    }
}