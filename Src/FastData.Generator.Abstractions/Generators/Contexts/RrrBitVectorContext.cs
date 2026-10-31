using Genbox.FastData.Generators.Abstracts;

namespace Genbox.FastData.Generators.Contexts;

/// <summary>Provides block-based bit-vector data with combinatorial or raw-mask payloads.</summary>
public sealed class RrrBitVectorContext(ulong minValue, ulong maxValue, int blockSize, byte[] classes, uint[] offsets, ulong[]? blockIndices = null) : IContext
{
    /// <summary>Gets the minimum original value represented by the bit vector.</summary>
    public ulong MinValue { get; } = minValue;

    /// <summary>Gets the maximum original value represented by the bit vector.</summary>
    public ulong MaxValue { get; } = maxValue;

    /// <summary>Gets the number of bits per compressed block.</summary>
    public int BlockSize { get; } = blockSize;

    /// <summary>Gets the popcount class for each compressed block.</summary>
    public byte[] Classes { get; } = classes;

    /// <summary>Gets the offset table for each compressed block.</summary>
    public uint[] Offsets { get; } = offsets;

    /// <summary>Gets raw 15-bit masks, or an empty array when classes and offsets encode the blocks.</summary>
    public ushort[] Masks { get; init; } = [];

    /// <summary>Gets whether blocks use raw masks instead of combinatorial encoding.</summary>
    public bool UsesRawMasks => Masks.Length != 0;

    /// <summary>Gets sorted occupied block identifiers for sparse storage, or an empty array for direct dense indexing.</summary>
    public ulong[] BlockIndices { get; } = blockIndices ?? [];

    /// <summary>Gets whether only occupied blocks are stored.</summary>
    public bool IsSparse => BlockIndices.Length != 0;

    /// <inheritdoc />
    public long GetOverheadBytes() => (Classes.LongLength * sizeof(byte)) + (Offsets.LongLength * sizeof(uint)) + (BlockIndices.LongLength * sizeof(ulong)) + (Masks.LongLength * sizeof(ushort));
}