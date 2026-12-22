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
    private const int BlocksPerSuperblock = RrrBitVectorContext.BlocksPerSuperblock;
    private readonly Layout _layout;
    private readonly TKey _maxValue;
    private readonly TKey _minValue;

    // allowMasks: false keeps the class/offset encoding even when raw masks are smaller.
    internal RrrBitVectorStructure(ReadOnlySpan<TKey> keys, bool typeReductionEnabled = true, bool allowMasks = true)
    {
        _minValue = keys[0];
        _maxValue = keys[^1];

        if (NumericType<TKey>.IsInteger)
            _layout = Measure(keys, typeReductionEnabled, allowMasks);
    }

    internal bool IsSparse => _layout.IsSparse;

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        if (!NumericType<TKey>.IsInteger)
            return new StructureInfo(StructureCapability.Membership) { Errors = ["Only integral keys are supported."] };

        List<(string Name, long Value)> dimensions = [];

        if (_layout.UsesMasks)
        {
            dimensions.Add(("masks", _layout.Slots));

            if (_layout.IsSparse)
                dimensions.Add(("blockIndices", _layout.Slots));
        }
        else
        {
            dimensions.AddRange([("classes", _layout.Slots), ("pointers", _layout.Slots), ("offsets", _layout.OffsetWords), ("binomials", RrrBlockCodec.Binomials.Length)]);

            if (_layout.IsSparse)
                dimensions.Add(("superblockIndices", _layout.Slots));
        }

        return new StructureInfo(StructureCapability.Membership)
        {
            MandatoryExits = [new ValueLessThanEarlyExit<TKey>(_minValue), new ValueGreaterThanEarlyExit<TKey>(_maxValue)],
            Dimensions = dimensions.ToArray(),
            OverheadBytes = _layout.OverheadBytes
        };
    }

    public RrrBitVectorContext Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        Debug.Assert(!keys.IsEmpty, "RrrBitVectorStructure requires at least one key.");
        return _layout.UsesMasks ? CreateMasks(keys.Span) : CreateEncoded(keys.Span);
    }

    // Only the block classes determine the layout. Leave ranking and writing offsets to Create.
    private Layout Measure(ReadOnlySpan<TKey> keys, bool typeReductionEnabled, bool allowMasks)
    {
        ulong min = MapKeyToSortable(_minValue);
        ulong previous = ulong.MaxValue;
        int occupied = 0;
        int occupiedBlocks = 0;
        ulong lastBlock = 0;
        ulong lastPointer = 0;
        ulong position = 0;
        int keyIndex = 0;

        while (keyIndex < keys.Length)
        {
            ushort mask = ReadBlock(keys, min, ref keyIndex, out ulong block);
            occupiedBlocks++;
            lastBlock = block;

            ulong superblock = block / BlocksPerSuperblock;

            if (superblock != previous)
            {
                occupied++;
                previous = superblock;
                lastPointer = position;
            }

            position += (uint)RrrBlockCodec.GetOffsetWidth(BitOperations.PopCount(mask));
        }

        // The last occupied superblock contains the maximum key, even for the full UInt64 universe.
        ulong superblocks = previous + 1;
        int pointerBytes = typeReductionEnabled ? GetStorageBytes(lastPointer) : sizeof(ulong);
        int indexBytes = typeReductionEnabled ? GetStorageBytes(previous) : sizeof(ulong);
        ulong denseBytes = superblocks * (ulong)(sizeof(ulong) + pointerBytes);
        ulong sparseBytes = (ulong)occupied * (ulong)(sizeof(ulong) + pointerBytes + indexBytes);

        // Ties go to direct indexing. Keep one offset word even when all blocks are empty or full.
        bool sparse = superblocks > int.MaxValue || sparseBytes < denseBytes;
        int offsetWords = Math.Max(1, (int)((position + 63) / 64));
        long overheadBytes = (long)(sparse ? sparseBytes : denseBytes) + ((long)offsetWords * sizeof(ulong)) + (RrrBlockCodec.Binomials.Length * sizeof(ushort));
        Layout encoded = new Layout(sparse, false, sparse ? occupied : (int)superblocks, offsetWords, pointerBytes, indexBytes, overheadBytes);

        if (!allowMasks)
            return encoded;

        // The encoding pays for a binomial table and a directory, so small or very sparse sets are smaller as raw masks.
        ulong blocks = lastBlock + 1;
        int blockIndexBytes = typeReductionEnabled ? GetStorageBytes(lastBlock) : sizeof(ulong);
        ulong denseMaskBytes = blocks * sizeof(ushort);
        ulong sparseMaskBytes = (ulong)occupiedBlocks * (ulong)(sizeof(ushort) + blockIndexBytes);
        bool sparseMasks = blocks > int.MaxValue || sparseMaskBytes < denseMaskBytes;
        ulong maskBytes = sparseMasks ? sparseMaskBytes : denseMaskBytes;

        // Masks answer without decoding, so they win ties.
        if (maskBytes > (ulong)overheadBytes)
            return encoded;

        int maskSlots = sparseMasks ? occupiedBlocks : (int)blocks;
        return new Layout(sparseMasks, true, maskSlots, 0, 0, blockIndexBytes, (long)maskBytes);
    }

    private RrrBitVectorContext CreateMasks(ReadOnlySpan<TKey> keys)
    {
        ulong min = MapKeyToSortable(_minValue);
        RrrBitVectorContext context = new RrrBitVectorContext(min, MapKeyToSortable(_maxValue))
        {
            Masks = new ushort[_layout.Slots],
            SparseIndices = _layout.IsSparse ? new ulong[_layout.Slots] : [],
            SparseIndexBytes = _layout.IndexBytes
        };

        int keyIndex = 0;
        int slot = 0;

        // Dense masks already hold zeros for empty blocks.
        while (keyIndex < keys.Length)
        {
            ushort mask = ReadBlock(keys, min, ref keyIndex, out ulong block);

            if (_layout.IsSparse)
                context.SparseIndices[slot] = block;
            else
                slot = (int)block;

            context.Masks[slot++] = mask;
        }

        return context;
    }

    private RrrBitVectorContext CreateEncoded(ReadOnlySpan<TKey> keys)
    {
        ulong min = MapKeyToSortable(_minValue);
        RrrBitVectorContext context = new RrrBitVectorContext(min, MapKeyToSortable(_maxValue))
        {
            Classes = new ulong[_layout.Slots],
            Pointers = new ulong[_layout.Slots],
            Offsets = new ulong[_layout.OffsetWords],
            Binomials = RrrBlockCodec.Binomials.ToArray(),
            SparseIndices = _layout.IsSparse ? new ulong[_layout.Slots] : [],
            PointerBytes = _layout.PointerBytes,
            SparseIndexBytes = _layout.IndexBytes
        };

        ulong previous = ulong.MaxValue;
        ulong position = 0;
        int keyIndex = 0;
        int slot = -1;

        while (keyIndex < keys.Length)
        {
            ushort mask = ReadBlock(keys, min, ref keyIndex, out ulong block);
            ulong superblock = block / BlocksPerSuperblock;

            if (superblock != previous)
            {
                previous = superblock;

                if (_layout.IsSparse)
                {
                    slot++;
                    context.SparseIndices[slot] = superblock;
                }
                else
                    slot = (int)superblock;

                context.Pointers[slot] = position;
            }

            int popCount = BitOperations.PopCount(mask);
            context.Classes[slot] |= (ulong)(uint)popCount << ((int)(block % BlocksPerSuperblock) * RrrBitVectorContext.ClassBits);

            int width = RrrBlockCodec.GetOffsetWidth(popCount);
            if (width == 0)
                continue;

            WriteOffset(context.Offsets, position, RrrBlockCodec.GetOffset(mask), width);
            position += (uint)width;
        }

        return context;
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

    private static int GetStorageBytes(ulong maximum) => maximum switch
    {
        <= byte.MaxValue => sizeof(byte),
        <= ushort.MaxValue => sizeof(ushort),
        <= uint.MaxValue => sizeof(uint),
        _ => sizeof(ulong)
    };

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

    private readonly record struct Layout(bool IsSparse, bool UsesMasks, int Slots, int OffsetWords, int PointerBytes, int IndexBytes, long OverheadBytes);
}