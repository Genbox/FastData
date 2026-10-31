using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Accumulators;

/// <summary>Measures how evenly sorted integer offsets fill their range.</summary>
/// <remarks>
/// The maximum deviation between normalized value and normalized rank is the Kolmogorov-Smirnov statistic against a uniform distribution
/// over the observed endpoints. Offsets are also counted in an <see cref="EqualRangeBucketAccumulator" /> for bucket entropy and the
/// index of dispersion (variance-to-mean ratio) of bucket occupancy.
/// </remarks>
internal sealed class IntDistributionStatsAccumulator
{
    private readonly EqualRangeBucketAccumulator _buckets;
    private double _maximumQuantileDeviation;

    public IntDistributionStatsAccumulator(int bucketCount, ulong totalRange)
    {
        UInt128 domainCardinality = UInt128.CreateChecked(totalRange) + UInt128.One;
        _buckets = new EqualRangeBucketAccumulator(bucketCount, domainCardinality);
    }

    public void Update(ulong offset, double normalizedValue, double normalizedIndex)
    {
        _maximumQuantileDeviation = Math.Max(_maximumQuantileDeviation, Math.Abs(normalizedValue - normalizedIndex));
        _buckets.UpdateSortedInteger(UInt128.CreateChecked(offset));
    }

    public IntDistributionStats Complete()
    {
        EqualRangeBucketStats bucketStats = _buckets.Snapshot();
        return new IntDistributionStats(bucketStats.Entropy, bucketStats.NormalizedEntropy, _maximumQuantileDeviation, _buckets.CalculateOccupancyDispersion());
    }
}