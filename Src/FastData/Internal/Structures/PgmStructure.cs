using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Genbox.FastData.Config;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.Contexts.Misc;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Generators.Extensions;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Pgm;
using Convert = System.Convert;

namespace Genbox.FastData.Internal.Structures;

internal sealed class PgmStructure<TKey, TValue> : IStructure<TKey, TValue, PgmContext<TKey, TValue>> where TKey : INumber<TKey>, IMinMaxValue<TKey>
{
    private readonly int _epsilon;
    private readonly int _epsilonRecursive;

    internal PgmStructure(int epsilon = 64, int epsilonRecursive = 4)
    {
        _epsilon = epsilon;
        _epsilonRecursive = epsilonRecursive;
    }

    private static TKey Sentinel => PgmTypeTraits<TKey>.MaxValue;

    public StructureInfo GetInfo(ReadOnlyMemory<TKey> keys)
    {
        StructureInfo info = new StructureInfo(StructureCapability.Membership | StructureCapability.KeyValueLookup | StructureCapability.Enumeration | StructureCapability.DirectAccess)
        {
            MandatoryExits = GetMandatoryExits(keys.Span[0], keys.Span[keys.Length - 1]),
            Dimensions = [("keys", keys.Length)],
            KeySlots = keys.Length,
            IsEstimate = true,
            Note = "Key storage only. Model segments and their memory usage are determined during generation."
        };

        bool supportedType = Type.GetTypeCode(typeof(TKey)).IsIntegral() || typeof(TKey) == typeof(float) || typeof(TKey) == typeof(double);
        if (!supportedType)
            info.Errors.Add("Only integral and floating-point keys are supported.");

        if (_epsilon <= 0 || _epsilonRecursive < 0)
            info.Errors.Add("PGM epsilon must be positive and recursive epsilon must be non-negative.");

        if (supportedType && keys.Span[keys.Length - 1] == Sentinel)
            info.Errors.Add("The value " + Convert.ToString(Sentinel, CultureInfo.InvariantCulture) + " is reserved as a sentinel.");

        return info;
    }

    public PgmContext<TKey, TValue> Create(ReadOnlyMemory<TKey> keys, ReadOnlyMemory<TValue> values)
    {
        Debug.Assert(!keys.IsEmpty, "PgmStructure requires at least one key.");
        Debug.Assert(values.IsEmpty || values.Length == keys.Length, "PgmStructure requires value count to match key count when values are present.");

        if (!NumericType<TKey>.IsInteger)
        {
            ulong[] coordinates = new ulong[keys.Length];
            for (int i = 0; i < coordinates.Length; i++)
                coordinates[i] = NumericPrediction.Coordinate(keys.Span[i]);

            PgmContext<ulong, TValue> integer = new PgmStructure<ulong, TValue>(_epsilon, _epsilonRecursive).Create(coordinates, values);
            PgmSegment<TKey>[] mapped = new PgmSegment<TKey>[integer.Segments.Length];

            for (int i = 0; i < mapped.Length; i++)
            {
                PgmSegment<ulong> segment = integer.Segments[i];
                TKey key = segment.Key == ulong.MaxValue ? Sentinel : NumericPrediction.FloatingKey<TKey>(segment.Key);
                mapped[i] = new PgmSegment<TKey>(key, segment.Slope, segment.Intercept);
            }

            return new PgmContext<TKey, TValue>(keys, values, mapped, integer.LevelsOffsets, _epsilon, _epsilonRecursive, integer.SegmentCount);
        }

        List<PgmSegment<TKey>> segments = new List<PgmSegment<TKey>>();
        List<int> levelsOffsets = new List<int>();
        BuildSegments(keys, _epsilon, _epsilonRecursive, segments, levelsOffsets);

        Debug.Assert(levelsOffsets.Count >= 2, "PgmStructure result creation requires at least one completed index level.");
        Debug.Assert(segments.Count >= levelsOffsets[1], "PgmStructure result creation requires level offsets to fit in the segment list.");
        return new PgmContext<TKey, TValue>(keys, values, segments.ToArray(), levelsOffsets.ToArray(), _epsilon, _epsilonRecursive, levelsOffsets[1] - 1);
    }

    // Segment prediction is only defined for keys inside the stored range.
    private static IEarlyExit[] GetMandatoryExits(TKey min, TKey max)
    {
        if (!NumericType<TKey>.IsInteger)
            return [new NaNOrOutOfRangeEarlyExit<TKey>(min, max)];

        List<IEarlyExit> exits = new List<IEarlyExit>(2);
        if (min > TKey.MinValue)
            exits.Add(new ValueLessThanEarlyExit<TKey>(min));

        if (max < TKey.MaxValue)
            exits.Add(new ValueGreaterThanEarlyExit<TKey>(max));

        return exits.ToArray();
    }

    private static void BuildSegments(ReadOnlyMemory<TKey> data, int epsilon, int epsilonRecursive, List<PgmSegment<TKey>> segments, List<int> levelsOffsets)
    {
        Debug.Assert(!data.IsEmpty, "PgmStructure segment construction requires at least one key.");

        int n = data.Length;
        levelsOffsets.Add(0);

        int BuildLevel(int eps, Func<int, TKey> input, int lastN)
        {
            int nSegments = MakeSegmentationPar(lastN, eps, input, segment => segments.Add(PgmSegmentExtensions.Create(segment)));

            if (segments.Count > 0 && segments[segments.Count - 1].Key == Sentinel)
                nSegments--;
            else
            {
                TKey lastKey = data.Span[n - 1];

                TKey sentinelMinusOne = PgmTypeTraits<TKey>.PreviousValue(Sentinel);
                if (segments[segments.Count - 1].Evaluate(sentinelMinusOne) < lastN)
                    segments.Add(new PgmSegment<TKey>(unchecked(lastKey + TKey.One), 0, lastN));

                segments.Add(new PgmSegment<TKey>(Sentinel, 0, lastN));
            }

            return nSegments;
        }

        int last = BuildLevel(epsilon, index => data.Span[index], n);
        levelsOffsets.Add(segments.Count);

        while (epsilonRecursive > 0 && last > 1)
        {
            int offset = levelsOffsets[levelsOffsets.Count - 2];
            last = BuildLevel(epsilonRecursive, index => segments[offset + index].Key, last);
            levelsOffsets.Add(segments.Count);
        }
    }

    private static int MakeSegmentation(int n, int start, int end, int epsilon, Func<int, TKey> input, Action<OptimalPiecewiseLinearModel<TKey>.CanonicalSegment> output)
    {
        Debug.Assert(n > 0, "PGM segmentation requires a positive item count.");
        Debug.Assert(start >= 0 && start < end && end <= n, "PGM segmentation requires a valid input range.");

        int c = 0;
        int capacity = (int)Math.Min(((long)end - start) + 1, 1 << 16);
        OptimalPiecewiseLinearModel<TKey> opt = new OptimalPiecewiseLinearModel<TKey>(epsilon, capacity);

        void AddPoint(TKey x, int y)
        {
            if (!opt.AddPoint(x, y))
            {
                output(opt.GetSegment());
                opt.AddPoint(x, y);
                c++;
            }
        }

        AddPoint(input(start), start);

        for (int i = start + 1; i < end - 1; i++)
        {
            if (input(i) == input(i - 1))
            {
                TKey next = PgmTypeTraits<TKey>.NextAfter(input(i));
                if (next < input(i + 1))
                    AddPoint(next, i);
            }
            else
                AddPoint(input(i), i);
        }

        if (end >= start + 2 && input(end - 1) != input(end - 2))
            AddPoint(input(end - 1), end - 1);

        if (end == n)
        {
            TKey tail = PgmTypeTraits<TKey>.NextAfter(input(n - 1));
            AddPoint(tail, n);
        }

        output(opt.GetSegment());
        return ++c;
    }

    private static int MakeSegmentationPar(int n, int epsilon, Func<int, TKey> input, Action<OptimalPiecewiseLinearModel<TKey>.CanonicalSegment> output)
    {
        Debug.Assert(n > 0, "Parallel PGM segmentation requires a positive item count.");

        ThreadPool.GetMaxThreads(out int maxThreads, out _);
        int parallelism = Math.Min(Math.Min(Environment.ProcessorCount, maxThreads), 20);
        int chunkSize = n / parallelism;

        if (parallelism <= 1 || n < 1 << 15)
            return MakeSegmentation(n, 0, n, epsilon, input, output);

        List<OptimalPiecewiseLinearModel<TKey>.CanonicalSegment>?[] results = new List<OptimalPiecewiseLinearModel<TKey>.CanonicalSegment>?[parallelism];
        int[] counts = new int[parallelism];

        Parallel.For(0, parallelism, new ParallelOptions { MaxDegreeOfParallelism = parallelism }, i =>
        {
            int first = i * chunkSize;
            int last = i == parallelism - 1 ? n : first + chunkSize;

            if (first > 0)
            {
                for (; first < last; ++first)
                {
                    if (input(first) != input(first - 1))
                        break;
                }

                if (first == last)
                    return;
            }

            List<OptimalPiecewiseLinearModel<TKey>.CanonicalSegment> local = new List<OptimalPiecewiseLinearModel<TKey>.CanonicalSegment>((int)(chunkSize / ((long)epsilon * epsilon)));
            results[i] = local;
            counts[i] = MakeSegmentation(n, first, last, epsilon, input, local.Add);
        });

        int total = 0;

        for (int i = 0; i < parallelism; i++)
        {
            total += counts[i];
            List<OptimalPiecewiseLinearModel<TKey>.CanonicalSegment>? local = results[i];
            if (local == null)
                continue;

            foreach (OptimalPiecewiseLinearModel<TKey>.CanonicalSegment cs in local)
                output(cs);
        }

        return total;
    }
}