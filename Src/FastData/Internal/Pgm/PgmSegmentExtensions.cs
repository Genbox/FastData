using System.Numerics;
using Genbox.FastData.Generators.Contexts.Misc;
using Genbox.FastData.Generators.Helpers;

namespace Genbox.FastData.Internal.Pgm;

internal static class PgmSegmentExtensions
{
    internal static PgmSegment<T> Create<T>(OptimalPiecewiseLinearModel<T>.CanonicalSegment cs)
    {
        T key = cs.GetFirstKey();
        (double slope, double intercept) = cs.GetFloatingPointSegment(key);
        if (intercept < 0)
            throw new OverflowException("Unexpected PGM segment intercept < 0.");
        if (intercept > int.MaxValue)
            throw new OverflowException("Unexpected PGM segment intercept > int.MaxValue.");
        return new PgmSegment<T>(key, (float)slope, (int)intercept);
    }

    internal static int Evaluate<T>(this PgmSegment<T> segment, T key) where T : INumber<T>
    {
        unchecked
        {
            double diff;

            if (typeof(T) == typeof(int))
            {
                uint k = (uint)(int)(object)key!;
                uint s = (uint)(int)(object)segment.Key!;
                diff = k - s;
            }
            else if (typeof(T) == typeof(long))
            {
                ulong k = (ulong)(long)(object)key!;
                ulong s = (ulong)(long)(object)segment.Key!;
                diff = k - s;
            }
            else if (typeof(T) == typeof(uint))
            {
                uint k = (uint)(object)key!;
                uint s = (uint)(object)segment.Key!;
                diff = k - s;
            }
            else if (typeof(T) == typeof(ulong))
            {
                ulong k = (ulong)(object)key!;
                ulong s = (ulong)(object)segment.Key!;
                diff = k - s;
            }
            else if (PgmTypeTraits<T>.IsFloatingPoint)
                diff = NumericPrediction.Coordinate(key!) - NumericPrediction.Coordinate(segment.Key!);
            else
            {
                long k = PgmTypeTraits<T>.ToInt64(key);
                long s = PgmTypeTraits<T>.ToInt64(segment.Key);
                diff = k - s;
            }

            // Matches reference: truncate slope*diff to integer first, then add intercept
            // as integer arithmetic. The reference does: size_t(slope * diff) + intercept.
            int pos = (int)(long)(segment.Slope * diff);
            return pos + segment.Intercept;
        }
    }
}