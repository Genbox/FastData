using System.Numerics;

namespace Genbox.FastData.Library.Analysis.Analysis.Helpers;

internal static class MathHelper
{
    // Supported keys are at most 64 bits wide, so the distance between sorted endpoints always fits in 64 bits. Truncating
    // sign-extends signed values, and wrapping 64-bit subtraction then yields that exact distance without 128-bit math.
    public static ulong CalculateRange<T>(T min, T max) where T : IBinaryInteger<T> => unchecked(ulong.CreateTruncating(max) - ulong.CreateTruncating(min));

    public static ulong ToUlong<T>(T value) where T : IBinaryInteger<T> => ulong.CreateTruncating(value);

    public static double Clamp01(double value) => Math.Min(1.0d, Math.Max(0.0d, value));

    /// <summary>Applies the SplitMix64 finalizer, a bijective 64-bit mixer whose output bits all depend on every input bit.</summary>
    public static ulong MixSplitMix64(ulong value)
    {
        unchecked
        {
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
            return value ^ (value >> 31);
        }
    }

    public static double NormalizeEntropy(double entropy, int valueCount) => valueCount <= 1 ? 0.0d : Clamp01(entropy / Math.Log2(valueCount));

    public static double CalculateBinaryEntropy(int setCount, int totalCount)
    {
        if (setCount == 0 || setCount == totalCount)
            return 0.0d;

        double ratio = setCount / (double)totalCount;
        double inverse = 1.0d - ratio;
        return -(ratio * Math.Log2(ratio)) - (inverse * Math.Log2(inverse));
    }

    // Sum Shannon information across non-empty frequency buckets.
    public static double CalculateEntropy(IEnumerable<int> counts, int totalCount)
    {
        double entropy = 0.0d;

        foreach (int count in counts)
            entropy += CalculateInformation(count, totalCount);

        return entropy;
    }

    public static double CalculateEntropy(ReadOnlySpan<int> counts, int totalCount)
    {
        double entropy = 0.0d;

        foreach (int count in counts)
            entropy += CalculateInformation(count, totalCount);

        return entropy;
    }

    public static double CalculateInformation(int count, int totalCount)
    {
        if (count == 0)
            return 0.0d;

        double p = count / (double)totalCount;
        return -(p * Math.Log2(p));
    }

    public static (double Entropy, double NormalizedEntropy) CalculateEntropyStats(ReadOnlySpan<int> counts, int totalCount, int bucketCount)
    {
        double entropy = CalculateEntropy(counts, totalCount);
        double normalizedEntropy = NormalizeEntropy(entropy, Math.Min(totalCount, bucketCount));
        return (entropy, normalizedEntropy);
    }

    // Sum binary Shannon entropy independently across each delta bit position.
    public static double CalculateDeltaBitEntropy(ReadOnlySpan<int> bitCounts, int totalCount)
    {
        double entropy = 0.0d;

        foreach (int oneCount in bitCounts)
            entropy += CalculateBinaryEntropy(oneCount, totalCount);

        return entropy;
    }
}