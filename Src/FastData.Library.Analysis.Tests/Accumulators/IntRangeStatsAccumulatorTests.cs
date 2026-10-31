using Genbox.FastData.Library.Analysis.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Tests.Accumulators;

public class IntRangeStatsAccumulatorTests
{
    [Fact]
    public void Complete_PreservesMixedRangeStatistics()
    {
        IntRangeStats stats = CompleteRanges([1, 3, 1, 2, 1, 3]);
        double expectedEntropy = -((3.0d / 6.0d) * Math.Log2(3.0d / 6.0d))
                                 - ((1.0d / 6.0d) * Math.Log2(1.0d / 6.0d))
                                 - ((2.0d / 6.0d) * Math.Log2(2.0d / 6.0d));

        Assert.Equal(1, stats.Min);
        Assert.Equal(3, stats.Max);
        Assert.Equal(11.0d / 6.0d, stats.Mean, 12);
        Assert.Equal(29.0d / 36.0d, stats.Variance, 12);
        Assert.Equal(6, stats.Count);
        Assert.Equal(expectedEntropy, stats.Entropy, 12);
        Assert.Equal(8, stats.ValuesInMultiValueRanges);
    }

    private static IntRangeStats CompleteRanges(int[] rangeSizes)
    {
        IntRangeStatsAccumulator accumulator = new IntRangeStatsAccumulator();

        for (int rangeIndex = 0; rangeIndex < rangeSizes.Length; rangeIndex++)
        {
            for (int valueIndex = 1; valueIndex < rangeSizes[rangeIndex]; valueIndex++)
                accumulator.Update(1UL);

            if (rangeIndex < rangeSizes.Length - 1)
                accumulator.Update(2UL);
        }

        return accumulator.Complete();
    }
}