using Genbox.FastData.Library.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Tests.Stats;

public class IntBitStatsTests
{
    [Theory]
    [InlineData(8, 0x3cUL, 0x0cUL, 0xc3UL, 0xcfUL, 2, 6, 2, true)]
    [InlineData(8, 0UL, 0UL, 0xffUL, 0xffUL, 0, 0, 8, true)]
    [InlineData(64, ulong.MaxValue, 0UL, 0UL, 0UL, 64, 64, 0, false)]
    public void DerivedMasks_BitWidthAndUsedBits_ReturnsExpectedValues(int bitWidth, ulong usedBitMask, ulong alwaysSetBitMask, ulong expectedAlwaysClearBitMask, ulong expectedConstantBitMask, int expectedVariableBitCount, int expectedSignificantBitWidth, int expectedTrailingZeroAlignment, bool expectedHasConstantBits)
    {
        IntBitStats stats = new IntBitStats(bitWidth, usedBitMask, alwaysSetBitMask, 0.0d, 0.0d, ReadOnlyMemory<int>.Empty, ReadOnlyMemory<int>.Empty, ReadOnlyMemory<int>.Empty);

        Assert.Equal(expectedAlwaysClearBitMask, stats.AlwaysClearBitMask);
        Assert.Equal(expectedConstantBitMask, stats.ConstantBitMask);
        Assert.Equal(expectedVariableBitCount, stats.VariableBitCount);
        Assert.Equal(expectedSignificantBitWidth, stats.SignificantBitWidth);
        Assert.Equal(expectedTrailingZeroAlignment, stats.TrailingZeroAlignment);
        Assert.Equal(expectedHasConstantBits, stats.HasConstantBits);
    }
}