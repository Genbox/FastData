using System.Numerics;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Internal;
using Genbox.FastData.Internal.Helpers;
using Genbox.FastData.Internal.Structures;
using Genbox.FastData.Library.Testing.Helpers;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Tests;

public class RrrBitVectorStructureTests
{
    // Every 15-bit mask grouped by popcount, in increasing order. A block's offset is its index in its group.
    private static readonly ushort[][] MasksByClass = Enumerable.Range(0, 16).Select(static popCount => Enumerable.Range(0, 1 << 15).Where(mask => BitOperations.PopCount((uint)mask) == popCount).Select(static mask => (ushort)mask).ToArray()).ToArray();

    [Fact]
    public void StoresOccupiedSuperblocksAcrossTheFullUInt64Universe()
    {
        ulong[] keys = [0, 1, 14, 15, ulong.MaxValue];
        RrrBitVectorStructure<ulong, byte> structure = new RrrBitVectorStructure<ulong, byte>(keys[0], keys[^1], allowMasks: false);
        RrrBitVectorContext context = structure.Create(keys, ReadOnlyMemory<byte>.Empty);
        Assert.True(context.IsSparse);
        Assert.Equal(new ulong[] { 0, ulong.MaxValue / 240 }, context.SparseIndices);

        // Blocks 0 and 1 hold three keys and one key. The last key is the first bit of the second block of its superblock.
        Assert.Equal(new ulong[] { 0x13, 0x10 }, context.Classes);
        Assert.Equal(new ulong[] { 0, 9 + 4 }, context.Pointers);

        // 2 class words, 2 one-byte pointers, 1 offset word, the binomial table, and 2 full-width superblock indices.
        Assert.Equal(16 + 2 + 8 + 480 + 16, context.GetOverheadBytes());
        AssertContainsExactly(keys, context, false);
    }

    [Fact]
    public void DenseSuperblocksUseDirectIndexing()
    {
        int[] keys = Enumerable.Range(-30, 60).ToArray();
        RrrBitVectorStructure<int, byte> structure = new RrrBitVectorStructure<int, byte>(keys[0], keys[^1], allowMasks: false);
        RrrBitVectorContext context = structure.Create(keys, ReadOnlyMemory<byte>.Empty);
        Assert.False(context.IsSparse);
        Assert.Equal(new ulong[] { 0xFFFF }, context.Classes);

        // Full blocks have no offset bits. One empty word keeps the array emittable.
        Assert.Equal(new ulong[] { 0 }, context.Offsets);
    }

    [Theory]
    [InlineData(true, 100, 50, true)]
    [InlineData(false, 100, 50, true)]
    [InlineData(true, 100, 70, true)]
    [InlineData(false, 100, 70, false)]
    [InlineData(true, 100, 95, false)]
    [InlineData(true, 65537, 4000, true)]
    [InlineData(false, 65537, 4000, true)]
    public void SelectsLayoutUsingConfiguredDirectoryWidth(bool reduce, int superblocks, int occupied, bool sparse)
    {
        // One key in each occupied superblock, with the occupied superblocks spread out.
        int[] keys = Enumerable.Range(0, occupied).Select(i => (int)((long)i * (superblocks - 1) / (occupied - 1)) * 240).ToArray();
        RrrBitVectorStructure<int, byte> structure = new RrrBitVectorStructure<int, byte>(keys[0], keys[^1], reduce, false);
        RrrBitVectorContext context = structure.Create(keys, ReadOnlyMemory<byte>.Empty);
        Assert.Equal(sparse, context.IsSparse);
        Assert.Equal(sparse ? occupied : superblocks, context.Classes.Length);
        AssertSmallestLayout(keys, reduce, context);
        AssertContainsExactly(keys, context, false);
    }

    [Fact]
    public void EqualStorageCostsUseDirectIndexingIncludingEmptySuperblocks()
    {
        // Ten superblocks at 9 bytes each cost the same as nine occupied ones at 10 bytes each.
        int[] keys = Enumerable.Range(0, 10).Where(static i => i != 5).Select(static i => i * 240).ToArray();
        RrrBitVectorStructure<int, byte> structure = new RrrBitVectorStructure<int, byte>(keys[0], keys[^1], allowMasks: false);
        RrrBitVectorContext context = structure.Create(keys, ReadOnlyMemory<byte>.Empty);
        Assert.False(context.IsSparse);
        Assert.Equal(new ulong[] { 1, 1, 1, 1, 1, 0, 1, 1, 1, 1 }, context.Classes);
        AssertSmallestLayout(keys, true, context);
    }

    [Fact]
    public void OffsetWidthsDistinguishTheMasksOfEachClass()
    {
        for (int popCount = 0; popCount <= 15; popCount++)
            Assert.Equal(OffsetWidth(popCount), RrrBlockCodec.GetOffsetWidth(popCount));
    }

    [Fact]
    public void PacksClassesOffsetsAndSampledPointers()
    {
        // Superblock 0: block 0 = {0, 14}, block 1 = {0}, block 2 full, block 15 = {14}. Superblock 1: block 0 = {0, 1}.
        // Aligned full runs follow.
        int[] keys = new[] { 0, 14, 15 }.Concat(Enumerable.Range(30, 15)).Concat([239, 240, 241]).Concat(Enumerable.Range(480, 12000)).ToArray();
        RrrBitVectorStructure<int, byte> structure = new RrrBitVectorStructure<int, byte>(keys[0], keys[^1], allowMasks: false);
        RrrBitVectorContext context = structure.Create(keys, ReadOnlyMemory<byte>.Empty);

        Assert.False(context.IsSparse);
        Assert.Equal(52, context.Classes.Length);
        Assert.Equal(0x1000_0000_0000_0F12UL, context.Classes[0]);
        Assert.Equal(0x2UL, context.Classes[1]);
        Assert.All(context.Classes.Skip(2), static word => Assert.Equal(ulong.MaxValue, word));

        // Class 2 takes 7 bits and class 1 takes 4; full blocks take none. Ranks: {0, 14} = C(14, 2), {0} = 0, {14} = 14, {0, 1} = 0.
        Assert.Equal(new ulong[] { 91UL | (0UL << 7) | (14UL << 11) | (0UL << 15) }, context.Offsets);
        Assert.Equal(new ulong[] { 0, 15 }, context.Pointers.Take(2));
        Assert.Equal(1, context.PointerBytes);

        // 52 class words, 52 one-byte pointers, 1 offset word, and the 15 x 16 table of 16-bit binomials.
        Assert.Equal((52 * 8) + 52 + 8 + 480, context.GetOverheadBytes());
        AssertSmallestLayout(keys, true, context);
        AssertContainsExactly(keys, context, true);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void TestSetsUseTheirSmallestLayoutAndDecodeToTheirKeys(bool reduce, bool allowMasks)
    {
        Check(RrrTestData.DenseRrrInt32, true);
        Check(RrrTestData.DenseRrrInt16, true);
        Check(RrrTestData.AlignedRunsInt32, true);
        Check(RrrTestData.SparseRrrInt64, false);
        Check(RrrTestData.SparseRrrUInt64, false);
        Check(RrrTestData.HalfFullInt32, true);
        Check(RrrTestData.VerySparseUInt32, false);

        void Check<TKey>(RrrTestSet<TKey> set, bool exhaustive) where TKey : INumber<TKey>, IMinMaxValue<TKey>
        {
            RrrBitVectorStructure<TKey, byte> structure = new RrrBitVectorStructure<TKey, byte>(set.Keys[0], set.Keys[^1], reduce, allowMasks);
            RrrBitVectorContext context = structure.Create(set.Keys, ReadOnlyMemory<byte>.Empty);

            // The expected encoded layouts hold for reduced storage, which is the default.
            if (reduce && !allowMasks)
                Assert.Equal(set.Sparse, context.IsSparse);

            AssertSmallestLayout(set.Keys, reduce, context, allowMasks);
            AssertContainsExactly(set.Keys, context, exhaustive);
        }
    }

    [Fact]
    public void SpreadKeysUseSparseMasksWhenTheyAreSmallerThanTheEncoding()
    {
        // One key per block: 7680 two-byte masks with four-byte block indices, against about twice that for sparse RRR.
        int[] keys = Enumerable.Range(0, 7680).Select(static i => i * 1000).ToArray();
        RrrBitVectorContext context = new RrrBitVectorStructure<int, byte>(keys[0], keys[^1]).Create(keys, ReadOnlyMemory<byte>.Empty);

        Assert.True(context.UsesMasks);
        Assert.True(context.IsSparse);
        Assert.Equal(4, context.SparseIndexBytes);
        Assert.Equal(7680 * (2 + 4), context.GetOverheadBytes());
        Assert.True(MeasureLayouts(keys, true)[1] > 2 * context.GetOverheadBytes());
        AssertSmallestLayout(keys, true, context, true);
        AssertContainsExactly(keys, context, false);
    }

    [Fact]
    public void SmallSetsUseDenseMasksInsteadOfTheBinomialTable()
    {
        int[] keys = [-20, -3, 0, 7, 20];
        RrrBitVectorContext context = new RrrBitVectorStructure<int, byte>(keys[0], keys[^1]).Create(keys, ReadOnlyMemory<byte>.Empty);

        Assert.True(context.UsesMasks);
        Assert.False(context.IsSparse);
        Assert.Empty(context.Binomials);
        Assert.Equal(new ushort[] { 1, (1 << 2) | (1 << 5) | (1 << 12), 1 << 10 }, context.Masks);
        Assert.Equal(3 * 2, context.GetOverheadBytes());
        AssertContainsExactly(keys, context, true);
    }

    [Fact]
    public void MasksSpanTheFullUInt64Universe()
    {
        ulong[] keys = [0, 1, 14, 15, ulong.MaxValue];
        RrrBitVectorContext context = new RrrBitVectorStructure<ulong, byte>(keys[0], keys[^1]).Create(keys, ReadOnlyMemory<byte>.Empty);

        Assert.True(context.UsesMasks);
        Assert.Equal(new ulong[] { 0, 1, ulong.MaxValue / 15 }, context.SparseIndices);
        Assert.Equal(new ushort[] { 0b100_0000_0000_0011, 1, 1 }, context.Masks);
        AssertContainsExactly(keys, context, false);
    }

    [Fact]
    public void RrrTestSetsCoverEveryClassAndOffsetsThatSpanWords()
    {
        RrrBitVectorStructure<int, byte> structure = new RrrBitVectorStructure<int, byte>(RrrTestData.DenseRrrInt32.Keys[0], RrrTestData.DenseRrrInt32.Keys[^1], allowMasks: false);
        RrrBitVectorContext context = structure.Create(RrrTestData.DenseRrrInt32.Keys, ReadOnlyMemory<byte>.Empty);
        HashSet<int> classes = [];
        bool spansWords = false;

        for (int slot = 0; slot < context.Classes.Length; slot++)
        {
            ulong position = context.Pointers[slot];

            for (int block = 0; block < 16; block++)
            {
                int popCount = (int)((context.Classes[slot] >> (block * 4)) & 15);
                int width = OffsetWidth(popCount);
                classes.Add(popCount);
                spansWords |= (int)(position & 63) + width > 64;
                position += (uint)width;
            }
        }

        Assert.Equal(Enumerable.Range(0, 16), classes.Order());
        Assert.True(spansWords);

        // Aligned runs have only empty and full blocks, which the classes alone describe.
        RrrBitVectorContext aligned = new RrrBitVectorStructure<int, byte>(0, RrrTestData.AlignedRunsInt32.Keys[^1], allowMasks: false).Create(RrrTestData.AlignedRunsInt32.Keys, ReadOnlyMemory<byte>.Empty);
        Assert.Equal(new ulong[] { 0 }, aligned.Offsets);
        Assert.All(aligned.Pointers, static pointer => Assert.Equal(0UL, pointer));
    }

    [Fact]
    public void InfoDescribesTheChosenLayout()
    {
        StructureInfo dense = new RrrBitVectorStructure<int, byte>(RrrTestData.DenseRrrInt32.Keys[0], RrrTestData.DenseRrrInt32.Keys[^1], allowMasks: false).GetInfo(RrrTestData.DenseRrrInt32.Keys);
        Assert.Equal(new[] { "classes", "pointers", "offsets", "binomials" }, dense.Dimensions.Select(static x => x.Name), StringComparer.Ordinal);

        StructureInfo sparse = new RrrBitVectorStructure<long, byte>(RrrTestData.SparseRrrInt64.Keys[0], RrrTestData.SparseRrrInt64.Keys[^1], allowMasks: false).GetInfo(RrrTestData.SparseRrrInt64.Keys);
        Assert.Equal(new[] { "classes", "pointers", "offsets", "binomials", "superblockIndices" }, sparse.Dimensions.Select(static x => x.Name), StringComparer.Ordinal);
        Assert.Equal(240, sparse.Dimensions[3].Value);
    }

    /// <summary>Computes the emitted bytes of dense and sparse RRR, then dense and sparse raw masks, independently of the structure.</summary>
    internal static long[] MeasureLayouts<TKey>(TKey[] keys, bool reduce) where TKey : INumber<TKey>, IMinMaxValue<TKey>
    {
        UInt128[] positions = keys.Select(key => UInt128.CreateTruncating(Int128.CreateChecked(key) - Int128.CreateChecked(keys[0]))).ToArray();
        UInt128 superblocks = (positions[^1] / 240) + 1;
        UInt128 blocks = (positions[^1] / 15) + 1;
        (UInt128 Block, int PopCount)[] occupied = positions.GroupBy(static position => position / 15).Select(static group => (group.Key, group.Count())).ToArray();
        long[] superblockBits = occupied.GroupBy(static block => block.Block / 16).Select(static group => group.Sum(static block => (long)OffsetWidth(block.PopCount))).ToArray();
        long offsetBits = superblockBits.Sum();

        // The stream is never empty, and the 15 x 16 table of 16-bit binomials is always emitted.
        long offsetBytes = (Math.Max(1, (offsetBits + 63) / 64) * 8) + (15 * 16 * 2);
        int pointerBytes = Bytes((UInt128)(offsetBits - superblockBits[^1]));

        return
        [
            superblocks > int.MaxValue ? long.MaxValue : ((long)superblocks * (8 + pointerBytes)) + offsetBytes,
            ((long)superblockBits.Length * (8 + pointerBytes + Bytes(superblocks - 1))) + offsetBytes,
            blocks > int.MaxValue ? long.MaxValue : (long)blocks * 2,
            (long)occupied.Length * (2 + Bytes(blocks - 1))
        ];

        int Bytes(UInt128 maximum)
        {
            if (!reduce || maximum > uint.MaxValue)
                return 8;

            if (maximum > ushort.MaxValue)
                return 4;

            return maximum > byte.MaxValue ? 2 : 1;
        }
    }

    private static int OffsetWidth(int popCount) => MasksByClass[popCount].Length == 1 ? 0 : BitOperations.Log2((uint)MasksByClass[popCount].Length - 1) + 1;

    private static void AssertSmallestLayout<TKey>(TKey[] keys, bool reduce, RrrBitVectorContext context, bool allowMasks = false) where TKey : INumber<TKey>, IMinMaxValue<TKey>
    {
        long[] layouts = MeasureLayouts(keys, reduce);
        int chosen = (context.UsesMasks ? 2 : 0) + (context.IsSparse ? 1 : 0);

        // Masks win ties because they need no decoding, then direct indexing wins ties.
        int[] preference = allowMasks ? [2, 3, 0, 1] : [0, 1];
        long smallest = preference.Min(index => layouts[index]);
        Assert.Equal(smallest, context.GetOverheadBytes());
        Assert.Equal(layouts[chosen], context.GetOverheadBytes());
        Assert.Equal(preference.First(index => layouts[index] == smallest), chosen);
        Assert.Equal(context.GetOverheadBytes(), new RrrBitVectorStructure<TKey, byte>(keys[0], keys[^1], reduce, allowMasks).GetInfo(keys).OverheadBytes);
    }

    private static void AssertContainsExactly<TKey>(TKey[] keys, RrrBitVectorContext context, bool exhaustive) where TKey : INumber<TKey>, IMinMaxValue<TKey>
    {
        HashSet<TKey> present = new HashSet<TKey>(keys);
        Assert.All(keys, key => Assert.True(Contains(context, Position(key))));

        if (exhaustive)
        {
            for (TKey key = keys[0]; key < keys[^1]; key++)
                Assert.Equal(present.Contains(key), Contains(context, Position(key)));
        }
        else
            Assert.All(RrrTestData.Neighbours(keys, int.MaxValue).Where(key => key > keys[0] && key < keys[^1]), key => Assert.False(Contains(context, Position(key))));

        ulong Position(TKey key) => (ulong)(Int128.CreateChecked(key) - Int128.CreateChecked(keys[0]));
    }

    // Decodes the stored format directly: the offset selects a mask from the enumerated masks of the block's class.
    private static bool Contains(RrrBitVectorContext context, ulong position)
    {
        if (context.UsesMasks)
        {
            int block = context.IsSparse ? Array.BinarySearch(context.SparseIndices, position / 15) : (int)(position / 15);
            return block >= 0 && ((context.Masks[block] >> (int)(position % 15)) & 1) != 0;
        }

        int slot = context.IsSparse ? Array.BinarySearch(context.SparseIndices, position / 240) : (int)(position / 240);

        if (slot < 0)
            return false;

        int within = (int)(position % 240);
        ulong classes = context.Classes[slot];
        ulong start = context.Pointers[slot];

        for (int block = 0; block < within / 15; block++)
            start += (uint)OffsetWidth((int)((classes >> (block * 4)) & 15));

        int popCount = (int)((classes >> (within / 15 * 4)) & 15);
        int width = OffsetWidth(popCount);
        int offset = 0;

        for (int i = 0; i < width; i++)
        {
            ulong bit = start + (uint)i;
            offset |= (int)((context.Offsets[bit / 64] >> (int)(bit % 64)) & 1) << i;
        }

        return ((MasksByClass[popCount][offset] >> (within % 15)) & 1) != 0;
    }
}