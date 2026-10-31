using Genbox.FastData.Library.Analysis.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Tests.Accumulators;

public class StringLengthStatsAccumulatorTests
{
    [Fact]
    public void Complete_ReturnsSortedFrequencies()
    {
        StringLengthStatsAccumulator accumulator = new StringLengthStatsAccumulator();
        accumulator.Update(5);
        accumulator.Update(2);
        accumulator.Update(5);

        StringLengthStats stats = accumulator.Complete();

        Assert.Equal(2, stats.Min);
        Assert.Equal(5, stats.Max);
        Assert.Equal(12, stats.Total);
        Assert.Equal(3, stats.Count);
        Assert.Equal([new StringLengthFrequency(2, 1), new StringLengthFrequency(5, 2)], stats.Frequencies.ToArray());
    }
}