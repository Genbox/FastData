using System.Numerics;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Library.Testing.Helpers;

/// <summary>Key sets for the RRR bit vector: data shapes for size comparisons, and sets that exercise each part of the lookup.</summary>
internal static class RrrTestData
{
    private const int BlockSize = 15;
    private const int SuperblockSize = BlockSize * 16;

    /// <summary>Gets signed keys whose smallest layout is dense RRR: block and superblock edges, a full and an empty block, every class, spread keys, and runs.</summary>
    public static RrrTestSet<int> DenseRrrInt32 { get; } = new RrrTestSet<int>("DenseRrr_Int32", CreateDenseRrrInt32(), false);

    /// <summary>Gets keys over the whole Int16 range whose smallest layout is dense RRR.</summary>
    public static RrrTestSet<short> DenseRrrInt16 { get; } = new RrrTestSet<short>("DenseRrr_Int16", CreateDenseRrrInt16(), false);

    /// <summary>Gets block-aligned runs, whose blocks are all empty or full and need no offset bits.</summary>
    public static RrrTestSet<int> AlignedRunsInt32 { get; } = new RrrTestSet<int>("AlignedRuns_Int32", CreateAlignedRuns(), false);

    /// <summary>Gets clusters from Int64.MinValue to Int64.MaxValue whose smallest layout is sparse RRR.</summary>
    public static RrrTestSet<long> SparseRrrInt64 { get; } = new RrrTestSet<long>("SparseRrr_Int64", CreateClusters<long>([long.MinValue, -4_000_000_000_007, -100, 1L << 40, long.MaxValue - 499]), true);

    /// <summary>Gets clusters over the whole UInt64 range whose smallest layout is sparse RRR.</summary>
    public static RrrTestSet<ulong> SparseRrrUInt64 { get; } = new RrrTestSet<ulong>("SparseRrr_UInt64", CreateClusters<ulong>([0, (1UL << 63) - 250, ulong.MaxValue - 499]), true);

    /// <summary>Gets half-full spread keys, where nearly every block has one of the widest offsets.</summary>
    public static RrrTestSet<int> HalfFullInt32 { get; } = new RrrTestSet<int>("HalfFull_Int32", Uniform(600, 0.5, 7).Select(static key => key - 300).ToArray(), false);

    /// <summary>Gets very sparse spread keys, where most stored superblocks hold a single key.</summary>
    public static RrrTestSet<uint> VerySparseUInt32 { get; } = new RrrTestSet<uint>("VerySparse_UInt32", Uniform(700, 0.001, 7).Select(static key => (uint)key + 3_000_000_000).ToArray(), true);

    /// <summary>Creates sorted keys spread evenly at random: <paramref name="count" /> distinct values out of <c>count / density</c>.</summary>
    public static int[] Uniform(int count, double density, int seed = 1)
    {
        int universe = (int)(count / density);
        Random random = new Random(seed);
        int[] keys = new int[count];
        int taken = 0;
        int value = 0;

        // Selection sampling: each value is taken with the probability that keeps the result exactly count long.
        while (taken < count)
        {
            if (random.Next(universe - value) < count - taken)
                keys[taken++] = value;

            value++;
        }

        return keys;
    }

    /// <summary>Creates sorted keys in runs of consecutive values separated by gaps, with random lengths in the given inclusive ranges.</summary>
    public static int[] Clustered(int count, int minRun, int maxRun, int minGap, int maxGap, int seed = 1)
    {
        Random random = new Random(seed);
        int[] keys = new int[count];
        int taken = 0;
        int value = 0;

        while (taken < count)
        {
            int run = random.Next(minRun, maxRun + 1);

            for (int i = 0; i < run && taken < count; i++)
                keys[taken++] = value + i;

            value += run + random.Next(minGap, maxGap + 1);
        }

        return keys;
    }

    /// <summary>Returns the absent values next to each key, evenly thinned to at most <paramref name="limit" />.</summary>
    public static TKey[] Neighbours<TKey>(TKey[] keys, int limit) where TKey : INumber<TKey>, IMinMaxValue<TKey>
    {
        HashSet<TKey> present = new HashSet<TKey>(keys);
        List<TKey> absent = [];

        foreach (TKey key in keys)
        {
            if (key != TKey.MinValue && present.Add(key - TKey.One))
                absent.Add(key - TKey.One);

            if (key != TKey.MaxValue && present.Add(key + TKey.One))
                absent.Add(key + TKey.One);
        }

        if (absent.Count <= limit)
            return absent.ToArray();

        TKey[] sample = new TKey[limit];

        for (int i = 0; i < sample.Length; i++)
            sample[i] = absent[(int)((long)i * absent.Count / limit)];

        return sample;
    }

    private static int[] CreateDenseRrrInt32()
    {
        const int origin = -5000;
        SortedSet<int> positions = [];

        // The first and last bit of block 0, the first bit of block 1, and both sides of the first superblock edge.
        positions.UnionWith([0, BlockSize - 1, BlockSize, SuperblockSize - 1, SuperblockSize]);

        // Block 2 is full and block 3 stays empty.
        positions.UnionWith(Enumerable.Range(2 * BlockSize, BlockSize));

        // One block of every class from 0 through 15. Stepping by 7 visits all 15 bits before repeating.
        for (int popCount = 0; popCount <= BlockSize; popCount++)
        {
            for (int i = 0; i < popCount; i++)
                positions.Add(((20 + popCount) * BlockSize) + ((i * 7) % BlockSize));
        }

        // A quarter-full stretch has blocks of the wide middle classes, and runs have full and empty blocks with ragged edges.
        positions.UnionWith(Uniform(1000, 0.25, 3).Select(static key => key + (4 * SuperblockSize)));
        positions.UnionWith(Clustered(9000, 30, 90, 30, 90, 3).Select(static key => key + (21 * SuperblockSize)));

        return positions.Select(static position => origin + position).ToArray();
    }

    private static short[] CreateDenseRrrInt16()
    {
        SortedSet<int> positions = [0, ushort.MaxValue];
        positions.UnionWith(Clustered(16000, 20, 60, 20, 200, 5).Where(static key => key < ushort.MaxValue));
        return positions.Select(static position => (short)(short.MinValue + position)).ToArray();
    }

    private static int[] CreateAlignedRuns()
    {
        List<int> keys = [];

        // Twenty full blocks, then twelve empty ones.
        for (int block = 0; block < 1600; block++)
        {
            if (block % 32 < 20)
                keys.AddRange(Enumerable.Range(block * BlockSize, BlockSize));
        }

        return keys.ToArray();
    }

    // Each cluster is 500 values wide: a solid run, every third value, a gap, and a solid tail that ends on the last value.
    private static TKey[] CreateClusters<TKey>(TKey[] starts) where TKey : INumber<TKey>
    {
        List<TKey> keys = [];

        foreach (TKey start in starts)
        {
            for (int i = 0; i < 500; i++)
            {
                if (i < 200 || (i < 330 && i % 3 == 0) || i >= 420)
                    keys.Add(start + TKey.CreateChecked(i));
            }
        }

        return keys.ToArray();
    }
}