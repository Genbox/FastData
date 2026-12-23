using Genbox.FastData.Internal;
using Genbox.FastData.Internal.Structures;

namespace Genbox.FastData.Tests;

public class EliasFanoStructureTests
{
    [Fact]
    public void GetLowerWordCount_LargeLowerBitStorage_ReturnsCountWithoutOverflow() => Assert.Equal(33_554_433, EliasFanoStructure<long, byte>.GetLowerWordCount(56_512_728, 38));

    [Fact]
    public void GetInfo_UInt64RangeAboveInt64Max_ReturnsError()
    {
        EliasFanoStructure<ulong, byte> structure = new EliasFanoStructure<ulong, byte>(0UL, 1UL << 63, 128);
        StructureInfo info = structure.GetInfo(new[] { 0UL, 1UL << 63 });
        Assert.False(info.IsSuccess);
        Assert.Equal("Only supported for ordered key ranges within Int64 bounds.", Assert.Single(info.Errors));
    }
}