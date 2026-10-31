using System.Numerics;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Normalization;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Accumulators;

/// <summary>Accumulates trusted normalized coordinates or sorted offsets into equal-range buckets.</summary>
/// <remarks>
/// Bucket counts, domain cardinality, and weights are positive; integer offsets are ordered and inside the domain.
/// <para>
/// Buckets are a dense count array, with occupancy and the peak bucket maintained incrementally. Integer bucket boundaries use
/// <see cref="UInt128" /> ceiling division, so bucket widths differ by at most one integer. Streamed sorted offsets advance a boundary cursor in
/// a merge-style walk. The batch methods instead binary-search each boundary (lower bound) and add whole runs; for floating-point input this is
/// chosen only when the estimated search cost is below one pass over the values.
/// </para>
/// </remarks>
internal sealed class EqualRangeBucketAccumulator
{
    private readonly int[] _counts;
    private readonly UInt128 _domainCardinality;
    private UInt128 _nextSortedIntegerBucketStart;
    private int _occupiedCount;
    private int _peakCount;
    private int _peakIndex;
    private int _sortedIntegerBucketIndex;
    private int _totalCount;

    public EqualRangeBucketAccumulator(int bucketCount)
    {
        _counts = new int[bucketCount];
    }

    public EqualRangeBucketAccumulator(int bucketCount, UInt128 domainCardinality)
    {
        int effectiveBucketCount = domainCardinality < UInt128.CreateChecked(bucketCount) ? int.CreateChecked(domainCardinality) : bucketCount;
        _counts = new int[effectiveBucketCount];
        _domainCardinality = domainCardinality;
        _nextSortedIntegerBucketStart = effectiveBucketCount == 1 ? domainCardinality : GetIntegerBucketStart(1);
    }

    public int BucketCount => _counts.Length;
    public ReadOnlySpan<int> Counts => _counts;

    public double CalculateOccupancyDispersion()
    {
        double mean = _totalCount / (double)_counts.Length;
        double variance = 0.0d;

        foreach (int count in _counts)
        {
            double difference = count - mean;
            variance += difference * difference;
        }

        return variance / _counts.Length / mean;
    }

    public static UInt128 CalculateIntegerDomainCardinality<T>(ReadOnlySpan<T> sortedValues) where T : struct, IBinaryInteger<T> => sortedValues.Length == 0 ? UInt128.Zero : UInt128.CreateChecked(MathHelper.CalculateRange(sortedValues[0], sortedValues[^1])) + UInt128.One;

    public void UpdateSortedInteger(UInt128 offset, int weight = 1)
    {
        int bucketIndex = _sortedIntegerBucketIndex;
        UInt128 nextBucketStart = _nextSortedIntegerBucketStart;

        while (bucketIndex < _counts.Length - 1 && offset >= nextBucketStart)
        {
            bucketIndex++;
            nextBucketStart = bucketIndex == _counts.Length - 1 ? _domainCardinality : GetIntegerBucketStart(bucketIndex + 1);
        }

        AddToBucket(bucketIndex, weight);
        _sortedIntegerBucketIndex = bucketIndex;
        _nextSortedIntegerBucketStart = nextBucketStart;
    }

    public void UpdateNormalized(double coordinate, int weight = 1) => AddToBucket(GetNormalizedBucketIndex(coordinate), weight);

    public void AccumulateSortedIntegers<T>(ReadOnlySpan<T> sortedValues, T minimum, CancellationToken token = default) where T : struct, IBinaryInteger<T>
    {
        int startIndex = 0;

        for (int bucketIndex = 0; bucketIndex < _counts.Length - 1; bucketIndex++)
        {
            CancellationHelper.ThrowIfCancellationRequested(bucketIndex, token);
            UInt128 nextBucketStart = GetIntegerBucketStart(bucketIndex + 1);
            int endIndex = FindIntegerLowerBound(sortedValues, minimum, nextBucketStart, startIndex, token);
            AddBatchToBucket(bucketIndex, endIndex - startIndex);
            startIndex = endIndex;
        }

        CancellationHelper.ThrowIfCancellationRequested(_counts.Length - 1, token);
        AddBatchToBucket(_counts.Length - 1, sortedValues.Length - startIndex);
    }

    public void AccumulateSortedFloatingPointValues<T>(ReadOnlySpan<T> sortedValues, in FloatNormalizationContext normalizer, CancellationToken token = default) where T : struct, IFloatingPointIeee754<T>
    {
        token.ThrowIfCancellationRequested();

        if (ShouldUseBinarySearch(sortedValues.Length, _counts.Length))
        {
            int startIndex = 0;

            for (int bucketIndex = 0; bucketIndex < _counts.Length - 1; bucketIndex++)
            {
                CancellationHelper.ThrowIfCancellationRequested(bucketIndex, token);
                int endIndex = FindFloatingPointLowerBound(sortedValues, in normalizer, bucketIndex + 1, startIndex, token);
                AddBatchToBucket(bucketIndex, endIndex - startIndex);
                startIndex = endIndex;
            }

            CancellationHelper.ThrowIfCancellationRequested(_counts.Length - 1, token);
            AddBatchToBucket(_counts.Length - 1, sortedValues.Length - startIndex);
            return;
        }

        for (int index = 0; index < sortedValues.Length; index++)
        {
            CancellationHelper.ThrowIfCancellationRequested(index, token);
            UpdateNormalized(normalizer.Normalize(double.CreateChecked(sortedValues[index])));
        }
    }

    public UInt128 GetIntegerBucketStart(int bucketIndex)
    {
        // Supported keys span at most 2^64 values, so multiplying by an int bucket index fits UInt128.
        UInt128 bucketCount = UInt128.CreateChecked(_counts.Length);
        return (((_domainCardinality * UInt128.CreateChecked(bucketIndex)) + bucketCount) - UInt128.One) / bucketCount;
    }

    public UInt128 GetIntegerBucketEnd(int bucketIndex) => bucketIndex == _counts.Length - 1 ? _domainCardinality - UInt128.One : GetIntegerBucketStart(bucketIndex + 1) - UInt128.One;
    public double GetFloatingPointBucketStart(double minimum, double maximum, int bucketIndex) => new FloatNormalizationContext(minimum, maximum).Denormalize(bucketIndex / (double)_counts.Length);
    public double GetFloatingPointBucketEnd(double minimum, double maximum, int bucketIndex) => new FloatNormalizationContext(minimum, maximum).Denormalize(GetNormalizedBucketEnd(bucketIndex));

    public EqualRangeBucketStats Snapshot()
    {
        (double entropy, double normalizedEntropy) = MathHelper.CalculateEntropyStats(_counts, _totalCount, _counts.Length);
        return new EqualRangeBucketStats(_totalCount, _occupiedCount, _peakIndex, _peakCount, entropy, normalizedEntropy);
    }

    private static bool ShouldUseBinarySearch(int valueCount, int bucketCount)
    {
        if (valueCount == 0)
            return false;

        int searchSteps = BitOperations.Log2((uint)valueCount) + 1;
        long estimatedSearchCost = (long)(bucketCount - 1) * searchSteps * 2L;
        return valueCount > estimatedSearchCost;
    }

    private static int FindIntegerLowerBound<T>(ReadOnlySpan<T> sortedValues, T minimum, UInt128 offset, int startIndex, CancellationToken token) where T : struct, IBinaryInteger<T>
    {
        int endIndex = sortedValues.Length;

        while (startIndex < endIndex)
        {
            token.ThrowIfCancellationRequested();
            int middleIndex = startIndex + ((endIndex - startIndex) / 2);
            UInt128 middleOffset = UInt128.CreateChecked(MathHelper.CalculateRange(minimum, sortedValues[middleIndex]));
            if (middleOffset < offset)
                startIndex = middleIndex + 1;
            else
                endIndex = middleIndex;
        }

        return startIndex;
    }

    private int FindFloatingPointLowerBound<T>(ReadOnlySpan<T> sortedValues, in FloatNormalizationContext normalizer, int targetBucket, int startIndex, CancellationToken token) where T : struct, IFloatingPointIeee754<T>
    {
        int endIndex = sortedValues.Length;

        while (startIndex < endIndex)
        {
            token.ThrowIfCancellationRequested();
            int middleIndex = startIndex + ((endIndex - startIndex) / 2);
            double coordinate = normalizer.Normalize(double.CreateChecked(sortedValues[middleIndex]));
            if (GetNormalizedBucketIndex(coordinate) < targetBucket)
                startIndex = middleIndex + 1;
            else
                endIndex = middleIndex;
        }

        return startIndex;
    }

    private void AddBatchToBucket(int bucketIndex, int count)
    {
        if (count > 0)
            AddToBucket(bucketIndex, count);
    }

    private void AddToBucket(int bucketIndex, int weight)
    {
        int bucketCount = checked(_counts[bucketIndex] + weight);
        int totalCount = checked(_totalCount + weight);
        if (_counts[bucketIndex] == 0)
            _occupiedCount++;

        if (bucketCount > _peakCount || (bucketCount == _peakCount && bucketIndex < _peakIndex))
        {
            _peakCount = bucketCount;
            _peakIndex = bucketIndex;
        }

        _counts[bucketIndex] = bucketCount;
        _totalCount = totalCount;
    }

    private int GetNormalizedBucketIndex(double coordinate) => Math.Min(_counts.Length - 1, (int)(MathHelper.Clamp01(coordinate) * _counts.Length));

    private double GetNormalizedBucketEnd(int bucketIndex) => bucketIndex == _counts.Length - 1 ? 1.0d : (bucketIndex + 1.0d) / _counts.Length;
}