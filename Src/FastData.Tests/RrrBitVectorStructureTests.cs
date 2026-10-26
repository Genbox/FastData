using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Internal.Structures;

namespace Genbox.FastData.Tests;

public class RrrBitVectorStructureTests
{
    [Fact]
    public void StoresOccupiedBlocksAcrossTheFullUInt64Universe()
    {
        ulong[] keys = [0, 1, 14, 15, ulong.MaxValue];
        RrrBitVectorStructure<ulong, byte> structure = new RrrBitVectorStructure<ulong, byte>(keys[0], keys[^1]);
        RrrBitVectorContext context = structure.Create(keys, ReadOnlyMemory<byte>.Empty);
        Assert.True(context.IsSparse);
        Assert.Equal(new ulong[] { 0, 1, ulong.MaxValue / 15 }, context.BlockIndices);
        Assert.True(context.UsesRawMasks);
        Assert.Equal(new ushort[] { 16387, 1, 1 }, context.Masks);
        Assert.Equal(30, context.GetOverheadBytes());
    }

    [Fact]
    public void DenseBlocksUseDirectIndexing()
    {
        int[] keys = Enumerable.Range(-30, 60).ToArray();
        RrrBitVectorStructure<int, byte> structure = new RrrBitVectorStructure<int, byte>(keys[0], keys[^1]);
        RrrBitVectorContext context = structure.Create(keys, ReadOnlyMemory<byte>.Empty);
        Assert.False(context.IsSparse);
        Assert.Equal(new ushort[] { 32767, 32767, 32767, 32767 }, context.Masks);
    }

    [Theory]
    [InlineData(true, 100, 50, true)]
    [InlineData(false, 100, 50, false)]
    [InlineData(true, 257, 128, true)]
    [InlineData(true, 65537, 20000, true)]
    [InlineData(false, 65537, 20000, false)]
    [InlineData(true, 100000, 38000, false)]
    public void SelectsLayoutUsingConfiguredDirectoryWidth(bool reduce, int blocks, int occupied, bool sparse)
    {
        int[] keys = Enumerable.Range(0, occupied - 1).Select(static block => block * 15).Append((blocks - 1) * 15).ToArray();
        RrrBitVectorStructure<int, byte> structure = new RrrBitVectorStructure<int, byte>(keys[0], keys[^1], reduce);
        RrrBitVectorContext context = structure.Create(keys, ReadOnlyMemory<byte>.Empty);
        Assert.Equal(sparse, context.IsSparse);
        Assert.All(context.Masks.Where(static mask => mask != 0), static mask => Assert.Equal((ushort)1, mask));
    }

    [Fact]
    public void EqualStorageCostsUseDenseMasksIncludingEmptyBlocks()
    {
        int[] keys = [0, 30];
        RrrBitVectorStructure<int, byte> structure = new RrrBitVectorStructure<int, byte>(keys[0], keys[^1]);
        RrrBitVectorContext context = structure.Create(keys, ReadOnlyMemory<byte>.Empty);
        Assert.False(context.IsSparse);
        Assert.Equal(new ushort[] { 1, 0, 1 }, context.Masks);
    }
}