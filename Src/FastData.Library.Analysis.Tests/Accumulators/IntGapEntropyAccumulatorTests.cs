using Genbox.FastData.Library.Analysis.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Tests.Accumulators;

public class IntGapEntropyAccumulatorTests
{
    [Fact]
    public void Complete_RemainsExactThrough256DistinctValuesAndTransitionsOn257th()
    {
        IntGapEntropyAccumulator exact = CreateSequentialAccumulator(IntGapEntropyAccumulator.ExactDistinctLimit);
        IntGapEntropyAccumulator hashed = CreateSequentialAccumulator(IntGapEntropyAccumulator.ExactDistinctLimit + 1);

        Assert.Equal(EntropyEstimationMode.Exact, exact.Complete().Mode);
        Assert.Equal(EntropyEstimationMode.HashedBuckets, hashed.Complete().Mode);
    }

    [Fact]
    public void Complete_IsBitForBitEquivalentToExactFrequencyEntropyAtLowCardinality()
    {
        ulong[] values = [11UL, 7UL, 11UL, 3UL, 7UL, 11UL, 19UL, 3UL, 11UL];
        Dictionary<ulong, int> frequencies = new Dictionary<ulong, int>();
        IntGapEntropyAccumulator accumulator = new IntGapEntropyAccumulator();

        foreach (ulong value in values)
        {
            frequencies[value] = frequencies.GetValueOrDefault(value) + 1;
            accumulator.Update(value);
        }

        double expectedEntropy = MathHelper.CalculateEntropy(frequencies.Values, values.Length);
        EntropyStats stats = accumulator.Complete();

        Assert.Equal(EntropyEstimationMode.Exact, stats.Mode);
        Assert.Equal(BitConverter.DoubleToInt64Bits(expectedEntropy), BitConverter.DoubleToInt64Bits(stats.EntropyEstimate));
        Assert.Equal(BitConverter.DoubleToInt64Bits(MathHelper.NormalizeEntropy(expectedEntropy, values.Length)), BitConverter.DoubleToInt64Bits(stats.NormalizedEntropy));
    }

    private static IntGapEntropyAccumulator CreateSequentialAccumulator(int observationCount)
    {
        IntGapEntropyAccumulator accumulator = new IntGapEntropyAccumulator();

        for (int i = 0; i < observationCount; i++)
            accumulator.Update((ulong)i);

        return accumulator;
    }
}