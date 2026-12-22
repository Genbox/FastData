using System.Runtime.InteropServices;
using Genbox.FastData.Generator.Lowering;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generator.DataStructures;

internal static class KeyLengthBuckets<TKey, TValue>
{
    private const int MaxUnrolledBucketSize = 5;
    private const int MaxPackedBuckets = 64;

    public static (IrBlock Body, IrVariableId LastLocal)? Lower(LoweringContext<TKey, TValue> lowering, KeyLengthBucketsContext<TKey, TValue> context, EarlyExitLowerer exits)
    {
        IrDataId keys = lowering.ArrayLookup(context.Keys, context.Values);
        int[] offsets = context.BucketStarts;
        IrDataId starts = lowering.Storage.Unsigned("bucketStarts", offsets);
        IrVariableId bucketId = lowering.Builder.FindLocal("bucket", IrType.I32);
        IrVariableId indexId = lowering.Builder.FindLocal("index", IrType.I32);
        IrVariableId endId = lowering.Builder.FindLocal("end", IrType.I32);
        IrExpression bucket = Read(bucketId);
        IrExpression index = Read(indexId);
        IrExpression end = Read(endId);

        IrStatement Hit(IrExpression position) => If(lowering.Builder.Keys.Equal(Index(Read(keys), position), lowering.Key), Return(position));

        IrStatement initialize = Assign(bucketId, Subtract(lowering.Builder.Text.Length(lowering.Key), I32(context.MinLength)));
        IrStatement first = Assign(indexId, Int(Index(Read(starts), bucket)));
        IrStatement last = Assign(endId, Int(Index(Read(starts), Add(bucket, I32(1)))));
        IrStatement probe = Hit(index);
        IrStatement advance = Increment(indexId);
        IrStatement scan = While(Less(index, end), probe, advance);
        IrStatement miss = Return(I32(-1));

        int prefixLength = lowering.Body.Count;
        (int Min, int Max, bool HasEmpty)? sizes = Measure(offsets, context.Keys.Length);
        bool guarded = sizes != null && exits.GuardsLengthRange(context.MinLength, ((long)context.MinLength + offsets.Length) - 2);
        lowering.Body.AddRange([initialize, first, last, scan, miss]);
        if (sizes is not {} occupancy)
            return null;

        OffsetFormula? formula = guarded ? OffsetFormula.Find(offsets, occupancy.Min, occupancy.Max, occupancy.HasEmpty) : null;
        bool unroll = lowering.KeyType == IrType.String && lowering.Builder.Keys.FoldFunctionId == null &&
                      occupancy.Max <= MaxUnrolledBucketSize && !(occupancy.HasEmpty && occupancy.Min == 1 && occupancy.Max > 1);

        bool pack = unroll && occupancy is { Min: 2, Max: 2, HasEmpty: true } && starts.Type.ElementType == IrType.U8 && offsets.Length - 1 <= MaxPackedBuckets;
        if (formula == null && !unroll)
            return null;

        List<IrStatement> body = new List<IrStatement>(lowering.Body.Take(prefixLength)) { initialize };

        if (formula is {} arithmetic)
        {
            first = Assign(indexId, arithmetic.At(bucket, 0));
            last = Assign(endId, arithmetic.At(bucket, 1));
        }
        else if (pack)
        {
            // Each successful pair of offset reads has exactly one entry in this shorter table.
            ushort[] packed = new ushort[offsets.Length - 1];
            for (int i = 0; i < packed.Length; i++)
                packed[i] = (ushort)(offsets[i] | (offsets[i + 1] << 8));

            body.Add(Assign(endId, Int(Index(new IrPackedArrayLiteral<ushort>(packed), bucket))));
            first = Assign(indexId, And(end, I32(byte.MaxValue)));
            last = Assign(endId, Int(ShiftRight(Convert(IrType.U32, end), I32(8))));
        }

        body.Add(first);

        if (unroll && formula is { Shift: 0 })
        {
            // The entry guard proves the bucket exists and every bucket has exactly this many keys.
            for (int i = 0; i < occupancy.Max; i++)
                body.Add(Hit(i == 0 ? index : Add(index, I32(i))));

            body.Add(miss);
            return (new IrBlock(body.ToArray()), indexId);
        }

        body.Add(last);

        if (!unroll)
            body.Add(scan);
        else
        {
            IrExpression exhausted = formula is { Shift: 1 } periodic
                ? Equal(And(bucket, I32(1)), I32((int)periodic.Bias))
                : GreaterOrEqual(index, end);

            if (occupancy.HasEmpty)
                body.Add(If(exhausted, miss));

            for (int i = 0; i < occupancy.Max; i++)
            {
                if (i >= occupancy.Min)
                    body.Add(If(exhausted, miss));

                body.Add(probe);
                if (i + 1 < occupancy.Max)
                    body.Add(advance);
            }
        }

        body.Add(miss);
        return (new IrBlock(body.ToArray()), endId);
    }

    private static (int Min, int Max, bool HasEmpty)? Measure(int[] offsets, int keyCount)
    {
        if (offsets.Length < 2 || offsets[0] != 0 || offsets[^1] != keyCount || keyCount == 0)
            return null;

        int minimum = int.MaxValue;
        int maximum = 0;
        bool hasEmpty = false;

        for (int i = 1; i < offsets.Length; i++)
        {
            if (offsets[i] < offsets[i - 1])
                return null;

            int size = offsets[i] - offsets[i - 1];
            if (size == 0)
                hasEmpty = true;
            else
                minimum = Math.Min(minimum, size);

            maximum = Math.Max(maximum, size);
        }

        return (minimum, maximum, hasEmpty);
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct OffsetFormula(uint Multiplier, uint Bias, int Shift)
    {
        internal static OffsetFormula? Find(int[] offsets, int minimum, int maximum, bool hasEmpty)
        {
            if (minimum == maximum && !hasEmpty)
                return new OffsetFormula((uint)minimum, 0, 0);

            // An odd multiplier over two or four buckets captures alternating occupancies.
            for (int shift = 1; shift <= 2; shift++)
            {
                int scale = 1 << shift;
                if (offsets.Length <= 2 * scale)
                    continue;

                uint multiplier = (uint)offsets[scale];
                if ((multiplier & 1) == 0 || ((ulong)multiplier * (uint)(offsets.Length - 1)) + (uint)(scale - 1) > uint.MaxValue)
                    continue;

                long lower = 0;
                long upper = scale - 1;

                for (int i = 1; i < offsets.Length && lower <= upper; i++)
                {
                    long residual = ((long)offsets[i] << shift) - (multiplier * i);
                    lower = Math.Max(lower, residual);
                    upper = Math.Min(upper, (residual + scale) - 1);
                }

                if (lower <= upper)
                    return new OffsetFormula(multiplier, (uint)lower, shift);
            }

            return null;
        }

        internal IrExpression At(IrExpression bucket, int next)
        {
            if (Shift == 0)
                return Multiply(next == 0 ? bucket : Add(bucket, I32(1)), I32((int)Multiplier));

            IrExpression scaled = Multiply(Convert(IrType.U32, bucket), U32(Multiplier));
            return Int(ShiftRight(Add(scaled, U32(Bias + ((uint)next * Multiplier))), I32(Shift)));
        }
    }
}