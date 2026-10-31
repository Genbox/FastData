using System.Numerics;
using Genbox.FastData.Internal.Analysis.Properties;

namespace Genbox.FastData.Internal;

internal static class NumericAnalyzer
{
    internal static bool IsWellDistributed<TKey>(ReadOnlySpan<TKey> keys, NumericKeyProperties<TKey> props, int maxHistogramBuckets) where TKey : INumber<TKey>
    {
        if (keys.Length < 16)
            return false;

        int buckets = Math.Min(maxHistogramBuckets, keys.Length);
        if (buckets <= 1)
            return false;

        if (props.Range == 0)
            return false;

        Span<int> hist = stackalloc int[buckets];
        ulong min = unchecked((ulong)long.CreateTruncating(props.DataRanges.Min));

        foreach (TKey key in keys)
        {
            if (!TKey.IsFinite(key))
                return false;

            ulong value = unchecked((ulong)long.CreateTruncating(key));
            ulong diff = unchecked(value - min);
            int bucketIndex = (int)((diff * (ulong)buckets) / props.Range);
            if ((uint)bucketIndex >= (uint)buckets)
                bucketIndex = buckets - 1;
            hist[bucketIndex]++;
        }

        int minCount = int.MaxValue;
        int maxCount = 0;
        int sum = 0;

        for (int i = 0; i < buckets; i++)
        {
            int count = hist[i];
            sum += count;
            if (count < minCount)
                minCount = count;
            if (count > maxCount)
                maxCount = count;
        }

        if (minCount == 0)
            return false;

        int avg = sum / buckets;
        return maxCount - minCount <= avg;
    }
}