using Genbox.FastData.Generators.Abstracts;

namespace Genbox.FastData.Generators.Contexts;

/// <summary>Provides a bit vector stored as an RRR class/offset encoding of 15-bit blocks.</summary>
/// <remarks>
/// Blocks are grouped into superblocks: each superblock has one word of packed classes and one pointer into the offset stream.
/// Sparse storage keeps only the occupied superblocks and finds them through <see cref="SparseIndices" />.
/// When raw 15-bit masks are smaller than the encoding, <see cref="Masks" /> holds one mask per block instead, and sparse storage indexes blocks rather than superblocks.
/// </remarks>
public sealed class RrrBitVectorContext(ulong minValue, ulong maxValue) : IContext
{
    /// <summary>The number of bits per block.</summary>
    internal const int BlockSize = 15;

    /// <summary>The number of bits that hold one block's class.</summary>
    internal const int ClassBits = 4;

    /// <summary>The number of blocks whose classes share one word of <see cref="Classes" />.</summary>
    internal const int BlocksPerSuperblock = 64 / ClassBits;

    /// <summary>The number of offset bits for each class, ceil(log2(C(15, class))), packed like one word of <see cref="Classes" />.</summary>
    internal const ulong OffsetWidths = 0x0479_BCDD_DDCB_9740;

    /// <summary>Gets the minimum original value represented by the bit vector.</summary>
    public ulong MinValue { get; } = minValue;

    /// <summary>Gets the maximum original value represented by the bit vector.</summary>
    public ulong MaxValue { get; } = maxValue;

    /// <summary>Gets one word per stored superblock that packs the popcount class of each of its blocks, first block in the lowest bits.</summary>
    public ulong[] Classes { get; init; } = [];

    /// <summary>Gets the bit position in <see cref="Offsets" /> at which each stored superblock's offsets start.</summary>
    public ulong[] Pointers { get; init; } = [];

    /// <summary>Gets the bit stream of block offsets. A block's offset is its rank among the masks of its class.</summary>
    public ulong[] Offsets { get; init; } = [];

    /// <summary>Gets the binomial coefficients that decode an offset: row <c>bit</c>, column <c>remaining</c>, with 16 columns.</summary>
    public ushort[] Binomials { get; init; } = [];

    /// <summary>Gets raw 15-bit block masks, or an empty array when classes and offsets encode the blocks.</summary>
    public ushort[] Masks { get; init; } = [];

    /// <summary>Gets whether blocks are stored as raw masks instead of classes and offsets.</summary>
    public bool UsesMasks => Masks.Length != 0;

    /// <summary>Gets the sorted identifiers of the stored superblocks, or of the stored blocks when <see cref="UsesMasks" />, or an empty array for direct dense indexing.</summary>
    public ulong[] SparseIndices { get; init; } = [];

    /// <summary>Gets the emitted size of one element of <see cref="Pointers" />.</summary>
    public int PointerBytes { get; init; } = sizeof(ulong);

    /// <summary>Gets the emitted size of one element of <see cref="SparseIndices" />.</summary>
    public int SparseIndexBytes { get; init; } = sizeof(ulong);

    /// <summary>Gets whether only occupied superblocks, or occupied blocks for masks, are stored.</summary>
    public bool IsSparse => SparseIndices.Length != 0;

    /// <inheritdoc />
    public long GetOverheadBytes() => (Classes.LongLength * sizeof(ulong)) +
                                      (Pointers.LongLength * PointerBytes) +
                                      (Offsets.LongLength * sizeof(ulong)) +
                                      (Binomials.LongLength * sizeof(ushort)) +
                                      (Masks.LongLength * sizeof(ushort)) +
                                      (SparseIndices.LongLength * SparseIndexBytes);
}