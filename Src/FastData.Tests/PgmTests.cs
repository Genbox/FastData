using System.Numerics;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.Contexts.Misc;
using Genbox.FastData.Internal.Pgm;
using Genbox.FastData.Internal.Structures;

namespace Genbox.FastData.Tests;

public class PgmTests
{
    private static bool Contains<T>(T[] keys, int epsilon, T key) where T : INumber<T>, IMinMaxValue<T>
    {
        PgmStructure<T, byte> structure = new PgmStructure<T, byte>(epsilon);
        PgmContext<T, byte> ctx = structure.Create(keys, Array.Empty<byte>());
        PgmSegment<T>[] segments = ctx.Segments;

        int seg = 0;
        int segHi = segments.Length - 1;

        while (seg < segHi)
        {
            int mid = seg + ((segHi - seg) >> 1);
            if (Comparer<T>.Default.Compare(segments[mid + 1].Key, key) <= 0)
                seg = mid + 1;
            else
                segHi = mid;
        }

        int pos = segments[seg].Evaluate(key);
        int lo = Math.Max(0, pos - epsilon);
        int hi = Math.Min(keys.Length, pos + epsilon + 2);
        return Array.BinarySearch(keys, lo, hi - lo, key, Comparer<T>.Default) >= 0;
    }

    [Fact]
    public void OptimalPiecewiseLinearModel_FloatSlopeStaysWithinWindowForLargeRanks()
    {
        const int epsilon = 4;
        const int count = 40_000_000;

        // The steepest valid slope ends just above halfway between two floats, where rounding moves it the most.
        double step = (count + epsilon) / (0.5 * (1 + (0.9 * Math.Pow(2, -24)))) / count;
        OptimalPiecewiseLinearModel<uint> model = new OptimalPiecewiseLinearModel<uint>(epsilon, 16);
        List<(uint Key, int Rank)> points = [];

        for (int rank = 0; rank <= count; rank += 1000)
        {
            uint key = (uint)(rank * step);

            if (!model.AddPoint(key, rank))
            {
                AssertWithinWindow();
                points.Clear();
                Assert.True(model.AddPoint(key, rank));
            }

            points.Add((key, rank));
        }

        AssertWithinWindow();

        void AssertWithinWindow()
        {
            PgmSegment<uint> segment = PgmSegmentExtensions.Create(model.GetSegment());

            foreach ((uint key, int rank) in points)
            {
                int predicted = segment.Evaluate(key);
                Assert.InRange(rank, predicted - epsilon - 1, predicted + epsilon + 2);
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void PgmSegment_EvaluateSaturatesLargePositions(int intercept)
    {
        Assert.Equal(int.MaxValue, new PgmSegment<uint>(0, 1f, intercept).Evaluate(uint.MaxValue));
        Assert.Equal(int.MaxValue, new PgmSegment<long>(long.MinValue, 1f, intercept).Evaluate(long.MaxValue));
        Assert.Equal(intercept + 1000, new PgmSegment<int>(-1000, 1f, intercept).Evaluate(0));
    }

    [Theory]
    [InlineData(65536)] // The square wraps to zero in 32 bits
    [InlineData(int.MaxValue)]
    public void PgmStructure_AcceptsLargeEpsilonWithChunkedInput(int epsilon)
    {
        PgmContext<int, byte> context = new PgmStructure<int, byte>(epsilon).Create(Enumerable.Range(0, 1 << 16).ToArray(), ReadOnlyMemory<byte>.Empty);
        Assert.NotEmpty(context.Segments);
    }

    [Fact]
    public void PgmStructure_DenseKeysNeedOneSegment()
    {
        // The model already predicts past the last key near the sentinel, so upstream adds no tail segment.
        Assert.Equal(1, new PgmStructure<int, byte>().Create(Enumerable.Range(0, 1000).ToArray(), ReadOnlyMemory<byte>.Empty).SegmentCount);
        Assert.Equal(1, new PgmStructure<ulong, byte>().Create(Enumerable.Range(0, 1000).Select(static x => (ulong)x).ToArray(), ReadOnlyMemory<byte>.Empty).SegmentCount);
    }

    [Fact]
    public void PgmStructure_FindsDuplicateInt32Keys()
    {
        int[] keys = [1, 1, 2, 4, 4, 10, 100];

        Assert.True(Contains(keys, 4, 1));
        Assert.True(Contains(keys, 4, 4));
        Assert.True(Contains(keys, 4, 100));
        Assert.False(Contains(keys, 4, 3));
    }

    [Fact]
    public void PgmStructure_FindsFloatingPointKeys()
    {
        float[] keys = [-10.5f, -1.25f, 0f, 0.5f, 100.25f];

        Assert.True(Contains(keys, 4, -10.5f));
        Assert.True(Contains(keys, 4, 0f));
        Assert.True(Contains(keys, 4, 100.25f));
        Assert.False(Contains(keys, 4, 1.5f));
    }

    [Fact]
    public void PgmStructure_FindsInt64LargeGapKeys()
    {
        long[] keys = [long.MinValue, -10_000_000_000L, -1L, 0L, 10_000_000_000L, long.MaxValue - 1];

        Assert.True(Contains(keys, 8, long.MinValue));
        Assert.True(Contains(keys, 8, 0L));
        Assert.True(Contains(keys, 8, long.MaxValue - 1));
        Assert.False(Contains(keys, 8, 1L));
    }

    [Fact]
    public void PgmStructure_FindsUnsignedLargeGapKeys()
    {
        ulong[] keys = [0ul, 1ul, 4_294_967_296ul, 9_223_372_036_854_775_808ul, ulong.MaxValue - 1];

        Assert.True(Contains(keys, 8, 0ul));
        Assert.True(Contains(keys, 8, 4_294_967_296ul));
        Assert.True(Contains(keys, 8, ulong.MaxValue - 1));
        Assert.False(Contains(keys, 8, 2ul));
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(100000)]
    public void PgmStructure_PredictsNonlinearKeysAcrossRecursiveLevels(int count)
    {
        int[] keys = new int[count];
        for (int i = 0; i < keys.Length; i++)
            keys[i] = i + (int)(((long)i * i) / 8);

        PgmContext<int, byte> context = new PgmStructure<int, byte>(4, 1).Create(keys, ReadOnlyMemory<byte>.Empty);
        Assert.True(context.LevelsOffsets.Length > 2);

        // Each level predicts positions in the level below, starting with the original keys.
        for (int level = 0; level < context.LevelsOffsets.Length - 1; level++)
        {
            int first = context.LevelsOffsets[level];
            int end = context.LevelsOffsets[level + 1];
            int segment = first;
            int inputCount = level == 0 ? keys.Length : context.LevelsOffsets[level] - context.LevelsOffsets[level - 1] - 1;
            int epsilon = level == 0 ? context.Epsilon : context.EpsilonRecursive;

            for (int i = 0; i < inputCount; i++)
            {
                int key = level == 0 ? keys[i] : context.Segments[context.LevelsOffsets[level - 1] + i].Key;
                while (segment + 1 < end && context.Segments[segment + 1].Key <= key)
                    segment++;

                int predicted = context.Segments[segment].Evaluate(key);

                // Use the same rounding margins as the generated lookup.
                Assert.InRange(i, predicted - epsilon - (level == 0 ? 1 : 2), predicted + epsilon + 2);
            }
        }
    }

    [Fact]
    public void PgmStructure_RejectsSentinelKey()
    {
        PgmStructure<int, byte> structure = new PgmStructure<int, byte>();

        Assert.False(structure.GetInfo(new[] { 1, 3, int.MaxValue }).IsSuccess);
    }
}