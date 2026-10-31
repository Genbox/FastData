using Genbox.FastData.Library.Analysis.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Analysis.Normalization;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Tests.Accumulators;

public class FloatGapStatsAccumulatorTests
{
    [Fact]
    public void Complete_BucketsFourTimesMeanGapAndHandlesUnderflowedZeros()
    {
        FloatGapStatsAccumulator accumulator = new FloatGapStatsAccumulator();
        accumulator.Update(0.0d);
        accumulator.Update(0.0d);
        accumulator.Update(0.0d);
        accumulator.Update(1.0d);

        double[] values = [0.0d, double.Epsilon, 2.0d * double.Epsilon, 3.0d * double.Epsilon, double.MaxValue];
        FloatNormalizationContext normalizer = FloatNormalizationContext.Create(values[0], values[^1]);
        FloatGapStats stats = accumulator.Complete(values, in normalizer, TestContext.Current.CancellationToken);
        double expectedEntropy = -((0.75d * Math.Log2(0.75d)) + (0.25d * Math.Log2(0.25d)));

        Assert.Equal(0.0d, stats.Min);
        Assert.Equal(1.0d, stats.Max);
        Assert.Equal(0.25d, stats.Mean);
        Assert.Equal(0.1875d, stats.Variance);
        Assert.Equal(expectedEntropy, stats.Entropy, 12);
        Assert.Equal(expectedEntropy / 2.0d, stats.NormalizedEntropy, 12);
        Assert.Equal(1.0d, stats.MonotonicConsistency);
    }
}