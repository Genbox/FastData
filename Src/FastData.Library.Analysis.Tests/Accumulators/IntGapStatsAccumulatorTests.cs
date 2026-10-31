using Genbox.FastData.Library.Analysis.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Tests.Accumulators;

public class IntGapStatsAccumulatorTests
{
    [Fact]
    public void Complete_IncludesFinalRepeatedRunInPrimaryCounters()
    {
        IntGapStatsAccumulator accumulator = new IntGapStatsAccumulator();
        accumulator.Update(7UL);
        accumulator.Update(7UL);
        accumulator.Update(11UL);
        accumulator.Update(13UL);
        accumulator.Update(13UL);
        accumulator.Update(13UL);

        IntGapStats stats = accumulator.Complete();
        Assert.Equal(2, stats.RepeatedGapRunCount);
        Assert.Equal(5, stats.RepeatedGapCount);
        Assert.Equal(0.6d, stats.AdjacentMatchRatio);
        Assert.Equal(6, stats.DeltaBitCounts.Span[0]);
        Assert.Equal(3, stats.DeltaBitCounts.Span[1]);
        Assert.Equal(5, stats.DeltaBitCounts.Span[2]);
        Assert.Equal(4, stats.DeltaBitCounts.Span[3]);
    }
}