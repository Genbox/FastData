using System.Diagnostics;
using System.Numerics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Helpers;

namespace Genbox.FastData.Internal.Structures;

internal sealed class RrrBitVectorStructure<TKey, TValue> : IStructure<TKey, TValue, RrrBitVectorContext> where TKey : INumber<TKey>, IMinMaxValue<TKey>
{
    private const int BlockSize = RrrBitVectorContext.BlockSize;
    private const int MaxOffsetWidth = 13;
    private const int BlocksPerSuperblock = RrrBitVectorContext.BlocksPerSuperblock;
    private readonly TKey _maxValue;
    private readonly TKey _minValue;
    private readonly bool _typeReductionEnabled;
    private readonly bool _allowMasks;

    // allowMasks: false keeps the class/offset encoding even when raw masks are smaller.
    internal RrrBitVectorStructure(TKey minValue, TKey maxValue, bool typeReductionEnabled = true, bool allowMasks = true)
    {
        _minValue = minValue;
        _maxValue = maxValue;
        _typeReductionEnabled = typeReductionEnabled;
        _allowMasks = allowMasks;
    }

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        List<string> errors = [];
        List<(string Name, long Value)> dimensions = [];
        long overheadBytes = 0;

        if (!NumericType<TKey>.IsInteger)
            errors.Add("Only integral keys are supported.");
        else
        {
            RrrBitVectorContext context = Build(keys.Span);
            overheadBytes = context.GetOverheadBytes();

            if (context.UsesMasks)
            {
                dimensions.Add(("masks", context.Masks.Length));

                if (context.IsSparse)
                    dimensions.Add(("blockIndices", context.SparseIndices.Length));
            }
            else
            {
                dimensions.Add(("classes", context.Classes.Length));
                dimensions.Add(("pointers", context.Pointers.Length));
                dimensions.Add(("offsets", context.Offsets.Length));
                dimensions.Add(("binomials", context.Binomials.Length));

                if (context.IsSparse)
                    dimensions.Add(("superblockIndices", context.SparseIndices.Length));
            }
        }

        return new StructureInfo(StructureCapability.Membership)
        {
            Errors = errors,
            MandatoryExits = [new ValueLessThanEarlyExit<TKey>(_minValue), new ValueGreaterThanEarlyExit<TKey>(_maxValue)],
            Dimensions = dimensions.ToArray(),
            OverheadBytes = overheadBytes
        };
    }

    public RrrBitVectorContext Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        Debug.Assert(!keys.IsEmpty, "RrrBitVectorStructure requires at least one key.");
        return Build(keys.Span);
    }

    // Encodes the occupied superblocks, then stores them densely or sparsely, or as raw masks, whichever is smallest as emitted.
    private RrrBitVectorContext Build(ReadOnlySpan<TKey> keys)
    {
        ulong min = MapKeyToSortable(_minValue);
        ulong max = MapKeyToSortable(_maxValue);
        List<ulong> indices = [];
        List<ulong> classes = [];
        List<ulong> pointers = [];
        List<ulong> blockIds = [];
        List<ushort> masks = [];

        // Every occupied block has a key, so the widest offset per key bounds the stream.
        ulong[] offsets = new ulong[(((long)keys.Length * MaxOffsetWidth) / 64) + 2];
        ulong position = 0;
        int keyIndex = 0;

        while (keyIndex < keys.Length)
        {
            ushort mask = ReadBlock(keys, min, ref keyIndex, out ulong block);
            blockIds.Add(block);
            masks.Add(mask);

            ulong superblock = block / BlocksPerSuperblock;

            if (indices.Count == 0 || indices[^1] != superblock)
            {
                indices.Add(superblock);
                classes.Add(0);
                pointers.Add(position);
            }

            int popCount = BitOperations.PopCount(mask);
            classes[^1] |= (ulong)(uint)popCount << ((int)(block % BlocksPerSuperblock) * RrrBitVectorContext.ClassBits);

            int width = RrrBlockCodec.GetOffsetWidth(popCount);
            if (width == 0)
                continue;

            WriteOffset(offsets, position, RrrBlockCodec.GetOffset(mask), width);
            position += (uint)width;
        }

        // Divide the inclusive range without computing range + 1, which overflows for the full UInt64 universe.
        ulong superblocks = ((max - min) / (BlockSize * BlocksPerSuperblock)) + 1;
        int pointerBytes = GetStorageBytes(pointers.Count == 0 ? 0 : pointers[^1]);
        int indexBytes = GetStorageBytes(superblocks - 1);
        ulong denseBytes = superblocks * (ulong)(sizeof(ulong) + pointerBytes);
        ulong sparseBytes = (ulong)indices.Count * (ulong)(sizeof(ulong) + pointerBytes + indexBytes);

        // Dense storage is indexed directly, so it must fit in an array. Ties go to it, as it needs no binary search.
        bool sparse = superblocks > int.MaxValue || sparseBytes < denseBytes;
        int offsetWords = Math.Max(1, (int)((position + 63) / 64));
        ulong encodedBytes = (sparse ? sparseBytes : denseBytes) + ((ulong)offsetWords * sizeof(ulong)) + ((ulong)RrrBlockCodec.Binomials.Length * sizeof(ushort));

        // The encoding pays for a binomial table and a directory, so small or very sparse sets are smaller as raw masks.
        if (_allowMasks)
        {
            ulong blocks = ((max - min) / BlockSize) + 1;
            int blockIndexBytes = GetStorageBytes(blocks - 1);
            ulong denseMaskBytes = blocks * sizeof(ushort);
            ulong sparseMaskBytes = (ulong)masks.Count * (ulong)(sizeof(ushort) + blockIndexBytes);
            bool sparseMasks = blocks > int.MaxValue || sparseMaskBytes < denseMaskBytes;

            // Masks answer without decoding, so they win ties.
            if ((sparseMasks ? sparseMaskBytes : denseMaskBytes) <= encodedBytes)
            {
                return new RrrBitVectorContext(min, max)
                {
                    Masks = sparseMasks ? masks.ToArray() : SpreadMasks(masks, blockIds, blocks),
                    SparseIndices = sparseMasks ? blockIds.ToArray() : [],
                    SparseIndexBytes = blockIndexBytes
                };
            }
        }

        return new RrrBitVectorContext(min, max)
        {
            // A lookup never reads the pointer of an empty superblock, so dense storage leaves those at zero.
            Classes = sparse ? classes.ToArray() : Spread(classes, indices, superblocks),
            Pointers = sparse ? pointers.ToArray() : Spread(pointers, indices, superblocks),
            Offsets = offsets.AsSpan(0, offsetWords).ToArray(),
            Binomials = RrrBlockCodec.Binomials.ToArray(),
            SparseIndices = sparse ? indices.ToArray() : [],
            PointerBytes = pointerBytes,
            SparseIndexBytes = indexBytes
        };
    }

    // Offsets are packed back to back, so one can span two words.
    private static void WriteOffset(ulong[] offsets, ulong position, ulong offset, int width)
    {
        int word = (int)(position >> 6);
        int shift = (int)(position & 63);
        offsets[word] |= offset << shift;

        if (shift + width > 64)
            offsets[word + 1] |= offset >> (64 - shift);
    }

    // Places each occupied superblock's value at its own index, with zeros for the empty superblocks between them.
    private static ulong[] Spread(List<ulong> values, List<ulong> indices, ulong superblocks)
    {
        ulong[] dense = new ulong[superblocks];

        for (int i = 0; i < indices.Count; i++)
            dense[indices[i]] = values[i];

        return dense;
    }

    // Places each occupied block's mask at its own index. Empty blocks stay zero.
    private static ushort[] SpreadMasks(List<ushort> masks, List<ulong> blockIds, ulong blocks)
    {
        ushort[] dense = new ushort[blocks];

        for (int i = 0; i < blockIds.Count; i++)
            dense[blockIds[i]] = masks[i];

        return dense;
    }

    // Arrays are emitted in the narrowest unsigned type that holds their largest value.
    private int GetStorageBytes(ulong maximum)
    {
        if (!_typeReductionEnabled)
            return sizeof(ulong);

        return maximum switch
        {
            <= byte.MaxValue => sizeof(byte),
            <= ushort.MaxValue => sizeof(ushort),
            <= uint.MaxValue => sizeof(uint),
            _ => sizeof(ulong)
        };
    }

    // Reads the keys of the next occupied block. Keys are sorted, so a block's keys are adjacent.
    private static ushort ReadBlock(ReadOnlySpan<TKey> keys, ulong min, ref int keyIndex, out ulong block)
    {
        ulong normalized = MapKeyToSortable(keys[keyIndex]) - min;
        block = normalized / BlockSize;
        ushort mask = 0;

        do
        {
            mask |= (ushort)(1 << (int)(normalized % BlockSize));
            keyIndex++;

            if (keyIndex == keys.Length)
                break;

            normalized = MapKeyToSortable(keys[keyIndex]) - min;
        } while (normalized / BlockSize == block);

        return mask;
    }

    private static ulong MapKeyToSortable(TKey key) => unchecked(ulong.CreateTruncating(key) - ulong.CreateTruncating(TKey.MinValue));
}
