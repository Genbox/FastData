using System.Numerics;
using System.Runtime.CompilerServices;
using Genbox.FastData.Generators.Contexts.Misc;
using Genbox.FastData.Generators.Helpers;

namespace Genbox.FastData.Internal.Pgm;

/// <summary>Numeric construction and evaluation of PGM segments.</summary>
public static class PgmSegmentExtensions
{
    internal static PgmSegment<T> Create<T>(OptimalPiecewiseLinearModel<T>.CanonicalSegment segment) where T : INumber<T>, IMinMaxValue<T>
    {
        T key = segment.GetFirstKey();
        (double slope, double intercept) = segment.GetFloatingPointSegment(key);
        if (intercept < 0 || intercept > int.MaxValue)
            throw new OverflowException("PGM segment intercept must fit a nonnegative Int32.");

        return new PgmSegment<T>(key, (float)slope, (int)intercept);
    }

    /// <summary>Estimates a key's position using the segment's numeric model.</summary>
    public static int Evaluate<T>(this PgmSegment<T> segment, T key) where T : INumber<T>
    {
        unchecked
        {
            double difference;
            if (!NumericType<T>.IsInteger)
                difference = NumericPrediction.Coordinate(key) - NumericPrediction.Coordinate(segment.Key);
            else if (Unsafe.SizeOf<T>() == 4)
                difference = uint.CreateTruncating(key) - uint.CreateTruncating(segment.Key);
            else if (Unsafe.SizeOf<T>() == 8)
                difference = ulong.CreateTruncating(key) - ulong.CreateTruncating(segment.Key);
            else
                difference = long.CreateTruncating(key) - long.CreateTruncating(segment.Key);

            // Truncate the product before adding the intercept, and saturate like the generated lookup.
            double product = segment.Slope * difference;
            return product >= int.MaxValue - segment.Intercept ? int.MaxValue : (int)product + segment.Intercept;
        }
    }
}