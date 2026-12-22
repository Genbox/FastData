using System.Numerics;
using Genbox.FastData.Generators.Contexts;

namespace Genbox.FastData.Internal.Helpers;

/// <summary>Encodes 15-bit blocks as a popcount class and the block's rank among the masks of that class.</summary>
internal static class RrrBlockCodec
{
    private const int BlockSize = RrrBitVectorContext.BlockSize;
    private const int Columns = BlockSize + 1;
    private static readonly ushort[] _binomials = CreateBinomials();

    /// <summary>C(bit, remaining) at <c>bit * (BlockSize + 1) + remaining</c>, for every bit of a block.</summary>
    internal static ReadOnlySpan<ushort> Binomials => _binomials;

    /// <summary>The number of bits that distinguish the masks with the given popcount: ceil(log2(C(BlockSize, popCount))).</summary>
    internal static int GetOffsetWidth(int popCount) => (int)((RrrBitVectorContext.OffsetWidths >> (popCount * RrrBitVectorContext.ClassBits)) & ((1UL << RrrBitVectorContext.ClassBits) - 1));

    /// <summary>The rank of a mask among the masks with the same popcount, in the combinatorial number system.</summary>
    internal static uint GetOffset(ushort mask)
    {
        int remaining = BitOperations.PopCount(mask);
        uint offset = 0;

        // Each set bit, from the highest down, skips the masks that have a lower bit in its place.
        for (int bit = BlockSize - 1; bit >= 0; bit--)
        {
            if ((mask & (1 << bit)) == 0)
                continue;

            offset += Binomials[(bit * Columns) + remaining];
            remaining--;
        }

        return offset;
    }

    private static ushort[] CreateBinomials()
    {
        ushort[] table = new ushort[BlockSize * Columns];

        for (int n = 0; n < BlockSize; n++)
        {
            table[n * Columns] = 1;

            for (int k = 1; k <= n; k++)
                table[(n * Columns) + k] = (ushort)(table[(((n - 1) * Columns) + k) - 1] + table[((n - 1) * Columns) + k]);
        }

        return table;
    }
}