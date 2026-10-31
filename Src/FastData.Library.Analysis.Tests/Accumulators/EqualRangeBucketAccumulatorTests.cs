using Genbox.FastData.Library.Analysis.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Normalization;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Tests.Accumulators;

public class EqualRangeBucketAccumulatorTests
{
    [Fact]
    public void UpdateSortedInteger_UsesWeightsWithoutExpandingSparseValues()
    {
        EqualRangeBucketAccumulator accumulator = new EqualRangeBucketAccumulator(3, UInt128.CreateChecked(9));

        accumulator.UpdateSortedInteger(UInt128.Zero, 2);
        accumulator.UpdateSortedInteger(UInt128.CreateChecked(3), 3);
        accumulator.UpdateSortedInteger(UInt128.CreateChecked(8));

        EqualRangeBucketStats stats = accumulator.Snapshot();
        Assert.Equal([2, 3, 1], accumulator.Counts);
        Assert.Equal(6, stats.TotalCount);
        Assert.Equal(3, stats.OccupiedCount);
        Assert.Equal(1, stats.PeakIndex);
        Assert.Equal(3, stats.PeakCount);
        Assert.Equal(MathHelper.CalculateEntropy([2, 3, 1], 6), stats.Entropy);
        Assert.Equal(MathHelper.NormalizeEntropy(stats.Entropy, 3), stats.NormalizedEntropy);
    }

    [Fact]
    public void UpdateNormalized_ClampsCoordinatesAndIncludesUpperEndpoint()
    {
        EqualRangeBucketAccumulator accumulator = new EqualRangeBucketAccumulator(4);

        accumulator.UpdateNormalized(-1.0d);
        accumulator.UpdateNormalized(0.0d);
        accumulator.UpdateNormalized(0.249d);
        accumulator.UpdateNormalized(0.25d);
        accumulator.UpdateNormalized(0.5d);
        accumulator.UpdateNormalized(1.0d);
        accumulator.UpdateNormalized(2.0d);

        Assert.Equal([3, 1, 1, 2], accumulator.Counts);
    }

    [Fact]
    public void AccumulateSortedIntegers_MatchesStreamingUpdates()
    {
        long[] values = [long.MinValue, -10L, -1L, 0L, 10L, long.MaxValue];
        UInt128 domainCardinality = EqualRangeBucketAccumulator.CalculateIntegerDomainCardinality(values);
        EqualRangeBucketAccumulator streaming = new EqualRangeBucketAccumulator(5, domainCardinality);
        EqualRangeBucketAccumulator batch = new EqualRangeBucketAccumulator(5, domainCardinality);

        foreach (long value in values)
            streaming.UpdateSortedInteger(UInt128.CreateChecked(MathHelper.CalculateRange(values[0], value)));
        batch.AccumulateSortedIntegers(values, values[0], TestContext.Current.CancellationToken);

        Assert.Equal([1, 0, 4, 0, 1], batch.Counts);
        Assert.Equal(streaming.Counts, batch.Counts);
        Assert.Equal(streaming.Snapshot(), batch.Snapshot());
    }

    [Fact]
    public void AccumulateSortedFloatingPointValues_LargeInputMatchesStreamingUpdates()
    {
        const int bucketCount = 32;
        double[] values = new double[65_536];
        EqualRangeBucketAccumulator streaming = new EqualRangeBucketAccumulator(bucketCount);
        EqualRangeBucketAccumulator batch = new EqualRangeBucketAccumulator(bucketCount);
        FloatNormalizationContext normalizer = new FloatNormalizationContext(0.0d, 1.0d);

        for (int i = 0; i < values.Length; i++)
        {
            double value = i / (double)(values.Length - 1);
            values[i] = value;
            streaming.UpdateNormalized(value);
        }

        batch.AccumulateSortedFloatingPointValues(values, in normalizer, TestContext.Current.CancellationToken);

        Assert.Equal(streaming.Counts, batch.Counts);
        Assert.Equal(streaming.Snapshot(), batch.Snapshot());
    }

    [Fact]
    public void Snapshot_UsesFirstPeakAndRawBase2Entropy()
    {
        EqualRangeBucketAccumulator accumulator = new EqualRangeBucketAccumulator(3);
        accumulator.UpdateNormalized(1.0d, 2);
        accumulator.UpdateNormalized(0.5d);
        accumulator.UpdateNormalized(0.0d, 2);

        EqualRangeBucketStats stats = accumulator.Snapshot();
        Assert.Equal(5, stats.TotalCount);
        Assert.Equal(3, stats.OccupiedCount);
        Assert.Equal(0, stats.PeakIndex);
        Assert.Equal(2, stats.PeakCount);
        Assert.Equal(MathHelper.CalculateEntropy([2, 1, 2], 5), stats.Entropy);
    }
}