using Genbox.FastData.Library.Analysis.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Tests.Accumulators;

public class IntBitStatsAccumulatorTests
{
    [Fact]
    public void Complete_MasksSignedValuesToTheirDeclaredBitWidth()
    {
        IntBitStatsAccumulator<sbyte> accumulator = new IntBitStatsAccumulator<sbyte>();
        accumulator.Update(sbyte.MinValue);
        accumulator.Update(-1);

        IntBitStats stats = accumulator.Complete();

        Assert.Equal(8, stats.BitWidth);
        Assert.Equal(0xffUL, stats.UsedBitMask);
        Assert.Equal(0x80UL, stats.AlwaysSetBitMask);
        Assert.Equal(1.0d, stats.LowBitsEntropy);
        Assert.Equal(1.0d, stats.NormalizedLowBitsEntropy);
        Assert.Equal(0UL, stats.AlwaysClearBitMask);
        Assert.Equal(0x80UL, stats.ConstantBitMask);
        Assert.Equal(7, stats.VariableBitCount);
        Assert.Equal(0, stats.TrailingZeroAlignment);

        int[] lowByteCounts = stats.LowByteCounts.ToArray();
        Assert.Equal(256, lowByteCounts.Length);
        Assert.Equal(2, lowByteCounts.Sum());
        Assert.Equal(1, lowByteCounts[0x80]);
        Assert.Equal(1, lowByteCounts[0xff]);
        Assert.Equal(2, stats.SetBitCounts.Span[7]);
        Assert.Equal(1, stats.PopCountCounts.Span[1]);
        Assert.Equal(1, stats.PopCountCounts.Span[8]);
        Assert.Equal(0.125d, stats.ConstantBitRatio);
    }
}