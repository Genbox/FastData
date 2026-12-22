using System.Buffers.Binary;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Structures;

/// <summary>
/// Hyble is a displacement-based perfect hash structure.
/// Construction retries with different seeds. Each attempt multiplies every key's base hash code
/// by the seed, which changes the approx/bucket distribution via full-avalanche mixing. The winning
/// seed is stored in <see cref="Genbox.FastData.Generators.Contexts.HybleContext.Seed" /> so the generated hash function can
/// reproduce the exact same mapping at query time by emitting <c>hash(key) * seed</c>.
/// Approx reduction uses Math.BigMul (multiply-high), matching the original Hyble algorithm.
/// </summary>
internal sealed class HybleStructure<TKey, TValue> : IStructure<TKey, TValue, HybleContext<TKey, TValue>>
{
    private const uint MaxDisplacementBase = ushort.MaxValue - 64;
    private const uint DefaultKeysPerBucket = 5;
    private const uint DefaultDisplacementSearchStride = 57;
    private const uint MaxSeedAttempts = 256;
    private const ulong InitialSeed = 0x517CC1B727220A95; // odd — coprime to 2^64
    private const ulong SeedMult = 0x9E3779B97F4A7C15; // odd — Fibonacci hashing constant, keeps seed odd via multiply

    private readonly HashData _hashData;
    private readonly bool _storeHashCode;

    internal HybleStructure(HashData hashData, bool storeHashCode)
    {
        _hashData = hashData;
        _storeHashCode = storeHashCode;
    }

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        ulong range = GetApproxRange((uint)keys.Length);
        uint buckets = GetBucketCount((uint)keys.Length);

        StructureInfo info = new StructureInfo(StructureCapability.Membership | StructureCapability.KeyValueLookup)
        {
            Dimensions = [("keys", (long)range), ("displacements", buckets)],
            OverheadBytes = ((long)range * sizeof(ulong)) + ((long)buckets * sizeof(ushort)),
            KeySlots = (long)range,
            IsEstimate = true,
            Note = "Provisional layout; displacement construction must succeed. Hash storage and type reduction are determined during generation."
        };

        if (range > int.MaxValue - ushort.MaxValue || buckets == 0 || buckets > int.MaxValue)
            info.Errors.Add("The required key or bucket layout exceeds the supported index range.");

        return info;
    }

    public HybleContext<TKey, TValue>? Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values) => Create(keys, values, CancellationToken.None);

    public HybleContext<TKey, TValue>? Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Debug.Assert(!keys.IsEmpty, "HybleStructure requires at least one key.");
        Debug.Assert(values.IsEmpty || values.Length == keys.Length, "HybleStructure requires value count to match key count when values are present.");
        Debug.Assert(_hashData.HashCodes.Length >= keys.Length, "HybleStructure requires one hash code per key.");

        ReadOnlySpan<TKey> keySpan = keys.Span;
        ReadOnlySpan<TValue> valueSpan = values.Span;
        int keyCount = keySpan.Length;
        ulong[] baseHashCodes = _hashData.HashCodes;

        uint approxRange = (uint)GetApproxRange((uint)keyCount);
        uint bucketCount = GetBucketCount((uint)keyCount);
        uint bucketMask = bucketCount - 1;

        BuildWorkspace workspace = new BuildWorkspace(keyCount, (int)bucketCount, approxRange);
        ref ulong baseHashesRef = ref MemoryMarshal.GetReference(baseHashCodes.AsSpan());
        ref ulong seededHashesRef = ref MemoryMarshal.GetReference(workspace.Hashes.AsSpan());

        ulong seed = InitialSeed;

        for (uint attempt = 0; attempt < MaxSeedAttempts; attempt++)
        {
            token.ThrowIfCancellationRequested();

            // seed is always odd (InitialSeed is odd, SeedMult is odd, odd*odd=odd always),
            // so it is always coprime to 2^64 — guaranteeing a bijective multiplier.
            for (int i = 0; i < keyCount; i++)
                unchecked { Unsafe.Add(ref seededHashesRef, i) = Unsafe.Add(ref baseHashesRef, i) * seed; }

            if (TryBuild(keySpan, valueSpan, workspace, approxRange, bucketMask, seed, _storeHashCode, out HybleContext<TKey, TValue>? result, token))
                return result;

            unchecked { seed *= SeedMult; }
        }

        return null;
    }

    private static bool TryBuild(ReadOnlySpan<TKey> keySpan, ReadOnlySpan<TValue> valueSpan, BuildWorkspace workspace, uint approxRange, uint bucketMask, ulong seed, bool storeHashCode, [NotNullWhen(true)]out HybleContext<TKey, TValue>? result, CancellationToken token)
    {
        Debug.Assert(!keySpan.IsEmpty, "HybleStructure requires at least one key.");
        Debug.Assert(valueSpan.IsEmpty || valueSpan.Length == keySpan.Length, "HybleStructure requires value count to match key count when values are present.");
        Debug.Assert(workspace.Hashes.Length >= keySpan.Length, "HybleStructure requires one hash code per key.");
        Debug.Assert((seed & 1UL) == 1UL, "HybleStructure requires an odd seed to preserve hash bijection.");

        int keyCount = keySpan.Length;
        ulong[] hashes = workspace.Hashes;
        uint[] approxs = workspace.Approxs;
        int[] bucketsByKey = workspace.BucketsByKey;
        int[] bucketCounts = workspace.BucketCounts;
        int[] bucketStarts = workspace.BucketStarts;
        int[] bucketOffsets = workspace.BucketOffsets;
        int[] bucketOrder = workspace.BucketOrder;
        int[] bucketKeyIndices = workspace.BucketKeyIndices;
        ushort[] displacements = workspace.Displacements;
        byte[] freeBitmap = workspace.FreeBitmap;
        Array.Clear(bucketCounts);

        // Step 1: Hash and classify keys into buckets
        for (int i = 0; i < keyCount; i++)
        {
            (uint approx, int bucket) = ToApproxBucket(hashes[i], approxRange, bucketMask);
            approxs[i] = approx;
            bucketsByKey[i] = bucket;
            bucketCounts[bucket]++;
        }

        // Step 2: Build prefix-sum index for bucket membership
        bucketStarts[0] = 0;

        for (int i = 0; i < bucketCounts.Length; i++)
        {
            bucketStarts[i + 1] = bucketStarts[i] + bucketCounts[i];
            bucketOffsets[i] = bucketStarts[i];
            bucketOrder[i] = i;
        }

        for (int i = 0; i < keyCount; i++)
        {
            int bucket = bucketsByKey[i];
            int offset = bucketOffsets[bucket]++;
            bucketKeyIndices[offset] = i;
        }

        token.ThrowIfCancellationRequested();

        // Step 3: Check for approx collisions within buckets
        if (HasApproxCollision(bucketStarts, bucketCounts, bucketKeyIndices, approxs, token))
        {
            result = null;
            return false;
        }

        // Step 4: Sort buckets by size descending
        Array.Sort(bucketOrder, (a, b) =>
        {
            int sizeCompare = bucketCounts[b].CompareTo(bucketCounts[a]);
            return sizeCompare != 0 ? sizeCompare : a.CompareTo(b);
        });

        // Step 5: Find displacements
        Array.Clear(displacements);
        freeBitmap.AsSpan().Fill(byte.MaxValue);

        for (int order = 0; order < bucketOrder.Length; order++)
        {
            token.ThrowIfCancellationRequested();
            int bucket = bucketOrder[order];
            int size = bucketCounts[bucket];

            if (size == 0)
                continue;

            if (!TryFindDisplacement(bucket, bucketStarts, bucketCounts, bucketKeyIndices, approxs, freeBitmap, DefaultDisplacementSearchStride, out ushort displacement))
            {
                result = null;
                return false;
            }

            displacements[bucket] = displacement;
            MarkBucketAsUsed(bucket, bucketStarts, bucketCounts, bucketKeyIndices, approxs, displacement, freeBitmap);
        }

        // Step 6: Compute total table capacity. This must cover every possible lookup key, not
        // just the occupied indexes, because absent keys can produce any approx in [0, approxRange).
        ushort maxDisplacement = 0;

        for (int i = 0; i < displacements.Length; i++)
        {
            if (displacements[i] > maxDisplacement)
                maxDisplacement = displacements[i];
        }

        uint tableSize = approxRange + maxDisplacement;

        // Step 7: Scatter keys into the output array
        KeyValuePair<TKey, ulong>[] pairs = new KeyValuePair<TKey, ulong>[tableSize];
        TValue[]? denseValues = valueSpan.IsEmpty ? null : new TValue[tableSize];

        if (tableSize != (uint)keyCount)
        {
            // There are empty slots. Fill them with a valid placeholder key so that generated code
            // for languages like C++ and Rust always has a non-null value at every position.
            // Key comparison alone rejects non-members, so the placeholder key just needs to be
            // a valid value — we reuse the first key.
            ulong sentinel = GetSentinel(hashes, keyCount);
            KeyValuePair<TKey, ulong> fillEntry = new KeyValuePair<TKey, ulong>(keySpan[0], sentinel);

            for (uint i = 0; i < tableSize; i++)
                pairs[i] = fillEntry;

            if (denseValues != null)
            {
                for (uint i = 0; i < tableSize; i++)
                    denseValues[i] = valueSpan[0];
            }
        }

        for (int i = 0; i < keyCount; i++)
        {
            int bucket = bucketsByKey[i];
            uint index = approxs[i] + displacements[bucket];
            pairs[index] = new KeyValuePair<TKey, ulong>(keySpan[i], hashes[i]);

            if (denseValues != null)
                denseValues[index] = valueSpan[i];
        }

        result = new HybleContext<TKey, TValue>(pairs, displacements, approxRange, bucketMask, seed, denseValues, storeHashCode);
        return true;
    }

    private static bool HasApproxCollision(int[] bucketStarts, int[] bucketCounts, int[] bucketKeyIndices, uint[] approxs, CancellationToken token)
    {
        Debug.Assert(bucketStarts.Length == bucketCounts.Length + 1, "HybleStructure requires bucketStarts to include the trailing end offset.");
        Debug.Assert(bucketKeyIndices.Length == approxs.Length, "HybleStructure requires one bucket-key index per approx value.");

        for (int bucket = 0; bucket < bucketCounts.Length; bucket++)
        {
            int start = bucketStarts[bucket];
            int size = bucketCounts[bucket];

            for (int i = 1; i < size; i++)
            {
                token.ThrowIfCancellationRequested();
                uint approx = approxs[bucketKeyIndices[start + i]];

                for (int j = 0; j < i; j++)
                {
                    if (approxs[bucketKeyIndices[start + j]] == approx)
                        return true;
                }
            }
        }

        return false;
    }

    private static bool TryFindDisplacement(int bucket, int[] bucketStarts, int[] bucketCounts, int[] bucketKeyIndices, uint[] approxs, byte[] freeBitmap, uint stride, out ushort displacement)
    {
        Debug.Assert((uint)bucket < (uint)bucketCounts.Length, "Hyble displacement search requires a valid bucket index.");
        Debug.Assert(bucketStarts.Length == bucketCounts.Length + 1, "Hyble displacement search requires bucketStarts to include the trailing end offset.");
        Debug.Assert(bucketKeyIndices.Length == approxs.Length, "Hyble displacement search requires one bucket-key index per approx value.");
        Debug.Assert(stride > 0, "Hyble displacement search requires a positive stride.");

        int start = bucketStarts[bucket];
        int size = bucketCounts[bucket];

        for (uint displacementBase = 0; displacementBase <= MaxDisplacementBase; displacementBase += stride)
        {
            ulong globalFreeMask = ulong.MaxValue;

            for (int i = 0; i < size; i++)
            {
                int keyIndex = bucketKeyIndices[start + i];
                int bitIndex = checked((int)(approxs[keyIndex] + displacementBase));
                globalFreeMask &= ReadMask(freeBitmap, bitIndex);

                if (globalFreeMask == 0)
                    break;
            }

            if (globalFreeMask == 0)
                continue;

            displacement = (ushort)(displacementBase + (uint)BitOperations.TrailingZeroCount(globalFreeMask));
            return true;
        }

        displacement = 0;
        return false;
    }

    private static void MarkBucketAsUsed(int bucket, int[] bucketStarts, int[] bucketCounts, int[] bucketKeyIndices, uint[] approxs, ushort displacement, byte[] freeBitmap)
    {
        Debug.Assert((uint)bucket < (uint)bucketCounts.Length, "Hyble bitmap marking requires a valid bucket index.");
        Debug.Assert(bucketStarts.Length == bucketCounts.Length + 1, "Hyble bitmap marking requires bucketStarts to include the trailing end offset.");
        Debug.Assert(bucketKeyIndices.Length == approxs.Length, "Hyble bitmap marking requires one bucket-key index per approx value.");

        int start = bucketStarts[bucket];
        int size = bucketCounts[bucket];

        for (int i = 0; i < size; i++)
        {
            int keyIndex = bucketKeyIndices[start + i];
            int index = checked((int)(approxs[keyIndex] + displacement));
            ResetBit(freeBitmap, index);
        }
    }

    private static (uint approx, int bucket) ToApproxBucket(ulong hash, uint approxRange, uint bucketMask)
    {
        Debug.Assert(approxRange > 0, "Hyble approx/bucket mapping requires a positive approx range.");
        Debug.Assert((bucketMask & (bucketMask + 1)) == 0, "Hyble bucket mask must be one less than a power of two.");

        // Use multiply-high reduction matching the original Hyble algorithm (Reduce64).
        // This maps [0, 2^64) to [0, approxRange) uniformly without division.

        uint approx = Reduce64(hash, approxRange);
        int bucket = (int)(hash & bucketMask);
        return (approx, bucket);
    }

    /// <summary>Maps a 64-bit hash uniformly to [0, range) using the high 64 bits of hash * range.</summary>
    private static uint Reduce64(ulong hash, uint range)
    {
        Debug.Assert(range > 0, "Hyble hash reduction requires a positive range.");

        return (uint)Math.BigMul(hash, range, out _);
    }

    private static ulong ReadMask(byte[] bitmap, int bitIndex)
    {
        Debug.Assert(bitIndex >= 0, "Hyble bitmap reads require a non-negative bit index.");
        Debug.Assert((bitIndex >> 3) + sizeof(ulong) <= bitmap.Length, "Hyble bitmap reads require enough padded bytes.");

        int byteIndex = bitIndex >> 3;
        ulong value = BinaryPrimitives.ReadUInt64LittleEndian(bitmap.AsSpan(byteIndex, sizeof(ulong)));
        return value >> (bitIndex & 7);
    }

    private static void ResetBit(byte[] bitmap, int index)
    {
        Debug.Assert(index >= 0, "Hyble bitmap updates require a non-negative bit index.");
        Debug.Assert(index >> 3 < bitmap.Length, "Hyble bitmap updates require the bit index to fit in the bitmap.");

        bitmap[index >> 3] &= unchecked((byte)~(1 << (index & 7)));
    }

    private static uint GetBucketCount(uint numKeys) => RoundUpToPowerOf2(DivCeil(numKeys, DefaultKeysPerBucket));

    private static uint RoundUpToPowerOf2(uint value)
    {
        if (value <= 1)
            return 1;

        value--;
        value |= value >> 1;
        value |= value >> 2;
        value |= value >> 4;
        value |= value >> 8;
        value |= value >> 16;
        return value + 1;
    }

    private static ulong GetApproxRange(uint numKeys)
    {
        uint percent = DivCeil(numKeys, 100);
        uint coeff = Math.Min(DivCeil(numKeys, 1_000_000), 5u);
        return numKeys + ((ulong)coeff * percent);
    }

    private static uint DivCeil(uint a, uint b) => ((a + b) - 1) / b;

    private static ulong GetSentinel(ulong[] hashCodes, int count)
    {
        Debug.Assert(count > 0, "Hyble sentinel selection requires at least one hash code.");
        Debug.Assert(hashCodes.Length >= count, "Hyble sentinel selection requires hashCodes to contain count entries.");

        bool found = false;

        for (int i = 0; i < count; i++)
        {
            if (hashCodes[i] == ulong.MaxValue)
            {
                found = true;
                break;
            }
        }

        if (!found)
            return ulong.MaxValue;

        // Compute min/max of the actual hash values to find a boundary sentinel.
        ulong min = ulong.MaxValue;
        ulong max = ulong.MinValue;

        for (int i = 0; i < count; i++)
        {
            if (hashCodes[i] < min)
                min = hashCodes[i];

            if (hashCodes[i] > max)
                max = hashCodes[i];
        }

        if (max != ulong.MaxValue)
            return max + 1;

        if (min != 0)
            return min - 1;

        // Exhaustive search (extremely rare — all 64-bit values are used).
        ulong candidate = 1;

        while (true)
        {
            bool collision = false;

            for (int i = 0; i < count; i++)
            {
                if (hashCodes[i] == candidate)
                {
                    collision = true;
                    break;
                }
            }

            if (!collision)
                return candidate;

            candidate++;

            if (candidate == 0)
                throw new InvalidOperationException("Unable to find a sentinel hash value.");
        }
    }

    private sealed class BuildWorkspace
    {
        internal BuildWorkspace(int keyCount, int bucketCount, uint approxRange)
        {
            Hashes = new ulong[keyCount];
            Approxs = new uint[keyCount];
            BucketsByKey = new int[keyCount];
            BucketCounts = new int[bucketCount];
            BucketStarts = new int[bucketCount + 1];
            BucketOffsets = new int[bucketCount];
            BucketOrder = new int[bucketCount];
            BucketKeyIndices = new int[keyCount];
            Displacements = new ushort[bucketCount];

            ulong bitmapBits = approxRange + (ulong)ushort.MaxValue;
            int bitmapByteLength = (int)((bitmapBits + 7) / 8) + 7;
            FreeBitmap = new byte[bitmapByteLength];
        }

        internal ulong[] Hashes { get; }
        internal uint[] Approxs { get; }
        internal int[] BucketsByKey { get; }
        internal int[] BucketCounts { get; }
        internal int[] BucketStarts { get; }
        internal int[] BucketOffsets { get; }
        internal int[] BucketOrder { get; }
        internal int[] BucketKeyIndices { get; }
        internal ushort[] Displacements { get; }
        internal byte[] FreeBitmap { get; }
    }
}