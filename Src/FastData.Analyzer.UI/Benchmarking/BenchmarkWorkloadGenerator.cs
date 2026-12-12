using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Library.Analysis.Helpers;

namespace Genbox.FastData.Analyzer.UI.Benchmarking;

internal static class BenchmarkWorkloadGenerator
{
    public static GeneratedBenchmarkWorkload Generate(BenchmarkDataset dataset, BenchmarkWorkloadSpec workload, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Array keys = dataset.Keys;
        DeterministicRandom random = new DeterministicRandom(workload.Seed, token);

        // The keys are sorted, so the integer and floating-point samplers read their bounds from the ends.
        return dataset.DataType switch
        {
            TypeCode.SByte => GenerateCore((sbyte[])keys, dataset.DataType, workload, random, CreateMissingInteger, CreateRandomInteger),
            TypeCode.Byte => GenerateCore((byte[])keys, dataset.DataType, workload, random, CreateMissingInteger, CreateRandomInteger),
            TypeCode.Int16 => GenerateCore((short[])keys, dataset.DataType, workload, random, CreateMissingInteger, CreateRandomInteger),
            TypeCode.UInt16 => GenerateCore((ushort[])keys, dataset.DataType, workload, random, CreateMissingInteger, CreateRandomInteger),
            TypeCode.Int32 => GenerateCore((int[])keys, dataset.DataType, workload, random, CreateMissingInteger, CreateRandomInteger),
            TypeCode.UInt32 => GenerateCore((uint[])keys, dataset.DataType, workload, random, CreateMissingInteger, CreateRandomInteger),
            TypeCode.Int64 => GenerateCore((long[])keys, dataset.DataType, workload, random, CreateMissingInteger, CreateRandomInteger),
            TypeCode.UInt64 => GenerateCore((ulong[])keys, dataset.DataType, workload, random, CreateMissingInteger, CreateRandomInteger),
            TypeCode.Single => GenerateCore((float[])keys, dataset.DataType, workload, random, CreateMissingFloatingPoint, CreateRandomFloatingPoint),
            TypeCode.Double => GenerateCore((double[])keys, dataset.DataType, workload, random, CreateMissingFloatingPoint, CreateRandomFloatingPoint),
            TypeCode.String => GenerateCore((string[])keys, dataset.DataType, workload, random, CreateMissingString, CreateRandomString),
            _ => throw new InvalidDataException($"Unsupported benchmark data type '{dataset.DataType}'.")
        };
    }

    private static GeneratedBenchmarkWorkload GenerateCore<T>(T[] keys,
                                                              TypeCode dataType,
                                                              BenchmarkWorkloadSpec workload,
                                                              DeterministicRandom random,
                                                              Func<T[], int, DeterministicRandom, (T[] Values, int Outside)> createMissing,
                                                              Func<T[], int, DeterministicRandom, T[]> createRandom) where T : notnull
    {
        switch (workload.Kind)
        {
            case BenchmarkWorkloadKind.Existing:
            {
                // Every query hits, so only the queries need shuffling.
                T[] queries = keys.ToArray();
                Shuffle(queries, random);
                return GeneratedBenchmarkWorkload.Available(queries, Enumerable.Repeat(true, queries.Length).ToArray());
            }
            case BenchmarkWorkloadKind.Missing:
            {
                (T[] queries, int outside) = createMissing(keys, workload.QueryCount ?? keys.Length, random);

                if (queries.Length == 0)
                    return GeneratedBenchmarkWorkload.Unavailable($"No missing values exist in the finite {dataType} domain.");

                Shuffle(queries, random);
                return GeneratedBenchmarkWorkload.Available(queries, new bool[queries.Length], outside);
            }
            case BenchmarkWorkloadKind.Mixed:
                return CreateMixed(keys, dataType, workload, random, createMissing);
            case BenchmarkWorkloadKind.Random:
            {
                int queryCount = workload.QueryCount ?? BenchmarkLimits.DefaultQueryCount;
                T[] queries = createRandom(keys, queryCount, random);
                HashSet<T> existing = IndexKeys(keys, random.Token);
                bool[] expected = new bool[queries.Length];

                for (int i = 0; i < queries.Length; i++)
                {
                    CancellationHelper.ThrowIfCancellationRequested(i, random.Token);
                    expected[i] = existing.Contains(queries[i]);
                }

                return GeneratedBenchmarkWorkload.Available(queries, expected);
            }
            default:
                throw new InvalidDataException($"Unsupported benchmark workload '{workload.Kind}'.");
        }
    }

    private static GeneratedBenchmarkWorkload CreateMixed<T>(T[] keys,
                                                             TypeCode dataType,
                                                             BenchmarkWorkloadSpec workload,
                                                             DeterministicRandom random,
                                                             Func<T[], int, DeterministicRandom, (T[] Values, int Outside)> createMissing) where T : notnull
    {
        int queryCount = workload.QueryCount ?? BenchmarkLimits.DefaultQueryCount;
        int hitCount = (int)Math.Round(queryCount * workload.HitRatio, MidpointRounding.AwayFromZero);
        hitCount = Math.Clamp(hitCount, 0, queryCount);
        int missCount = queryCount - hitCount;
        T[] hits = CreateExistingSample(keys, hitCount, random);
        T[] misses = [];
        int outside = 0;

        if (missCount > 0)
        {
            (misses, outside) = createMissing(keys, missCount, random);

            if (misses.Length == 0)
                return GeneratedBenchmarkWorkload.Unavailable($"No missing values exist in the finite {dataType} domain.");
        }

        T[] queries = new T[queryCount];
        bool[] expected = new bool[queryCount];
        hits.CopyTo(queries, 0);
        expected.AsSpan(0, hitCount).Fill(true);
        misses.CopyTo(queries, hitCount);
        Shuffle(queries, random, expected);
        return GeneratedBenchmarkWorkload.Available(queries, expected, outside);
    }

    private static T[] CreateExistingSample<T>(T[] keys, int count, DeterministicRandom random)
    {
        T[] queries = new T[count];

        for (int i = 0; i < queries.Length; i++)
            queries[i] = keys[random.NextInt(keys.Length)];

        return queries;
    }

    private static void Shuffle<T>(T[] values, DeterministicRandom random, bool[]? expected = null)
    {
        for (int i = values.Length - 1; i > 0; i--)
        {
            int index = random.NextInt(i + 1);
            (values[i], values[index]) = (values[index], values[i]);

            if (expected != null)
                (expected[i], expected[index]) = (expected[index], expected[i]);
        }
    }

    // Integers are mapped to an unsigned order-preserving domain so one sampler serves signed and unsigned types.
    private static ulong ToOrdered<T>(T value) where T : IBinaryInteger<T>, IMinMaxValue<T> => ulong.CreateTruncating(Int128.CreateTruncating(value) - Int128.CreateTruncating(T.MinValue));

    private static T FromOrdered<T>(ulong value) where T : IBinaryInteger<T>, IMinMaxValue<T> => T.CreateTruncating(Int128.CreateTruncating(value) + Int128.CreateTruncating(T.MinValue));

    private static (T[] Values, int Outside) CreateMissingInteger<T>(T[] keys, int count, DeterministicRandom random) where T : IBinaryInteger<T>, IMinMaxValue<T>
    {
        ulong domainMaximum = ToOrdered(T.MaxValue);
        ulong minimum = ToOrdered(keys[0]);
        ulong maximum = ToOrdered(keys[^1]);

        List<MissingRange> interior = new List<MissingRange>();
        List<MissingRange> exterior = new List<MissingRange>(2);
        ulong interiorCount = 0;

        for (int i = 1; i < keys.Length; i++)
        {
            CancellationHelper.ThrowIfCancellationRequested(i, random.Token);
            ulong start = ToOrdered(keys[i - 1]) + 1;
            ulong width = ToOrdered(keys[i]) - start;
            if (width == 0)
                continue;

            interiorCount += width;
            interior.Add(new MissingRange(start, interiorCount));
        }

        ulong exteriorCount = minimum;
        if (exteriorCount > 0)
            exterior.Add(new MissingRange(0, exteriorCount));

        if (maximum < domainMaximum)
        {
            exteriorCount += domainMaximum - maximum;
            exterior.Add(new MissingRange(maximum + 1, exteriorCount));
        }

        if (interiorCount == 0 && exteriorCount == 0)
            return ([], 0);

        // Give in-range holes half the misses when possible, rather than benchmarking only range early exits.
        // Sample with replacement within each region, including when only one missing value remains.
        int insideCount;

        if (interiorCount == 0)
            insideCount = 0;
        else if (exteriorCount == 0)
            insideCount = count;
        else
            insideCount = (count + 1) / 2;
        T[] missing = new T[count];
        SampleMissingRanges(interior, missing.AsSpan(0, insideCount), random);
        SampleMissingRanges(exterior, missing.AsSpan(insideCount), random);
        return (missing, count - insideCount);
    }

    private static void SampleMissingRanges<T>(List<MissingRange> ranges, Span<T> destination, DeterministicRandom random) where T : IBinaryInteger<T>, IMinMaxValue<T>
    {
        if (destination.IsEmpty)
            return;

        ulong total = ranges[^1].CumulativeCount;

        for (int i = 0; i < destination.Length; i++)
        {
            ulong rank = random.NextUInt64(total);
            int lower = 0;
            int upper = ranges.Count - 1;

            while (lower < upper)
            {
                int middle = lower + ((upper - lower) / 2);
                if (rank < ranges[middle].CumulativeCount)
                    upper = middle;
                else
                    lower = middle + 1;
            }

            ulong previousCount = lower == 0 ? 0 : ranges[lower - 1].CumulativeCount;
            destination[i] = FromOrdered<T>(ranges[lower].Start + (rank - previousCount));
        }
    }

    private static (T[] Values, int Outside) CreateMissingFloatingPoint<T>(T[] keys, int count, DeterministicRandom random) where T : IFloatingPointIeee754<T>
    {
        // An open interval can be empty in the target precision. Select only gaps containing a representable value.
        List<int> gaps = [];
        for (int i = 1; i < keys.Length; i++)
        {
            CancellationHelper.ThrowIfCancellationRequested(i, random.Token);
            if (T.BitIncrement(keys[i - 1]) < keys[i])
                gaps.Add(i);
        }

        T[] missing = new T[count];
        if (gaps.Count == 0)
        {
            T below = T.BitDecrement(keys[0]);
            Array.Fill(missing, T.IsFinite(below) ? below : T.BitIncrement(keys[^1]));
            return (missing, count);
        }

        for (int i = 0; i < count; i++)
        {
            int right = gaps[random.NextInt(gaps.Count)];
            missing[i] = Interpolate(T.BitIncrement(keys[right - 1]), T.BitDecrement(keys[right]), random.NextDouble());
        }

        return (missing, 0);
    }

    private static T Interpolate<T>(T lower, T upper, double ratio) where T : IFloatingPointIeee754<T>
    {
        double value = ((1 - ratio) * double.CreateChecked(lower)) + (ratio * double.CreateChecked(upper));
        return T.Clamp(T.CreateTruncating(value), lower, upper);
    }

    private static T[] CreateRandomInteger<T>(T[] keys, int count, DeterministicRandom random) where T : IBinaryInteger<T>, IMinMaxValue<T>
    {
        ulong minimum = ToOrdered(keys[0]);
        ulong maximum = ToOrdered(keys[^1]);

        ulong width = unchecked((maximum - minimum) + 1);
        T[] values = new T[count];

        for (int i = 0; i < values.Length; i++)
        {
            ulong offset = width == 0 ? random.NextUInt64() : random.NextUInt64(width);
            values[i] = FromOrdered<T>(unchecked(minimum + offset));
        }

        return values;
    }

    private static T[] CreateRandomFloatingPoint<T>(T[] keys, int count, DeterministicRandom random) where T : IFloatingPointIeee754<T>
    {
        T[] values = new T[count];
        for (int i = 0; i < count; i++)
            values[i] = Interpolate(keys[0], keys[^1], random.NextDouble());

        return values;
    }

    private static HashSet<T> IndexKeys<T>(T[] keys, CancellationToken token) where T : notnull
    {
        HashSet<T> index = new HashSet<T>(keys.Length);
        for (int i = 0; i < keys.Length; i++)
        {
            CancellationHelper.ThrowIfCancellationRequested(i, token);
            index.Add(keys[i]);
        }

        return index;
    }

    private static string[] CreateRandomString(string[] keys, int count, DeterministicRandom random) =>
        SampleStrings(keys, count, random, null).Values;

    private static (string[] Values, int Outside) CreateMissingString(string[] keys, int count, DeterministicRandom random) =>
        SampleStrings(keys, count, random, IndexKeys(keys, random.Token));

    private static (string[] Values, int Outside) SampleStrings(string[] keys, int count, DeterministicRandom random, HashSet<string>? exclude)
    {
        HashSet<Rune> alphabet = [];
        // Track the latest valid miss for each observed UTF-16 length.
        Dictionary<int, string?> missesByLength = new Dictionary<int, string?>();
        foreach (string key in keys)
        {
            random.Token.ThrowIfCancellationRequested();
            missesByLength.TryAdd(key.Length, null);
            int index = 0;
            foreach (Rune scalar in key.AsSpan().EnumerateRunes())
            {
                CancellationHelper.ThrowIfCancellationRequested(index++, random.Token);
                alphabet.Add(scalar);
            }
        }

        // Match each scalar's UTF-16 width, so even supplementary characters preserve the template's length.
        Rune[] narrow = alphabet.Where(static rune => rune.IsBmp).ToArray();
        Rune[] wide = alphabet.Where(static rune => !rune.IsBmp).ToArray();
        string[] values = new string[count];
        long characters = 0;
        int outside = 0;
        string? fallback = null;
        char[] buffer = [];

        for (int i = 0; i < count; i++)
        {
            string template = keys[random.NextInt(keys.Length)];
            CheckPayload(characters + template.Length);

            if (buffer.Length < template.Length)
                buffer = new char[template.Length];

            // Mutate one scalar first to exercise shared prefixes and length guards. Broaden the search for dense sets.
            string? query = null;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                if (exclude != null && attempt < 4 && template.Length > 0)
                {
                    template.AsSpan().CopyTo(buffer);
                    int position = random.NextInt(template.Length);
                    if (char.IsLowSurrogate(template[position]))
                        position--;
                    Replace(position);
                }
                else
                {
                    for (int position = 0; position < template.Length;)
                        position += Replace(position);
                }

                string candidate = new string(buffer, 0, template.Length);
                if (exclude == null || !exclude.Contains(candidate))
                {
                    query = candidate;
                    break;
                }
            }

            if (query != null)
                missesByLength[template.Length] = query;
            else if (missesByLength[template.Length] is {} previous)
                query = previous;
            else
            {
                // A saturated alphabet may leave no absent string of the chosen length.
                fallback ??= OutsideLength();
                query = fallback;
                CheckPayload(characters + query.Length);
                outside++;
            }

            characters += query.Length;
            values[i] = query;

            int Replace(int position)
            {
                Rune[] choices = char.IsHighSurrogate(template[position]) ? wide : narrow;
                return choices[random.NextInt(choices.Length)].EncodeToUtf16(buffer.AsSpan(position));
            }
        }

        return (values, outside);

        static void CheckPayload(long characters)
        {
            if (characters > BenchmarkLimits.MaximumGeneratedQueryByteCount / sizeof(char))
                throw new InvalidDataException($"The generated string queries exceed the {BenchmarkLimits.MaximumGeneratedQueryByteCount.ToInvariant("N0")}-byte UTF-16 payload limit. Reduce the query count or key lengths.");
        }

        string OutsideLength()
        {
            int length = 1;
            while (missesByLength.ContainsKey(length))
                length++;
            return new string('_', length);
        }
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct MissingRange(ulong Start, ulong CumulativeCount);

    private sealed class DeterministicRandom(ulong seed, CancellationToken token)
    {
        private ulong _state = seed;
        private int _draw;
        public CancellationToken Token { get; } = token;

        public ulong NextUInt64()
        {
            unchecked
            {
                CancellationHelper.ThrowIfCancellationRequested(_draw++, Token);
                _state += 0x9E37_79B9_7F4A_7C15UL;
                ulong value = _state;
                value = (value ^ (value >> 30)) * 0xBF58_476D_1CE4_E5B9UL;
                value = (value ^ (value >> 27)) * 0x94D0_49BB_1331_11EBUL;
                return value ^ (value >> 31);
            }
        }

        public ulong NextUInt64(ulong exclusiveMaximum)
        {
            ulong threshold = unchecked(0UL - exclusiveMaximum) % exclusiveMaximum;
            ulong value;
            do
                value = NextUInt64();
            while (value < threshold);

            return value % exclusiveMaximum;
        }

        public int NextInt(int exclusiveMaximum) => (int)NextUInt64((uint)exclusiveMaximum);

        public double NextDouble() => (NextUInt64() >> 11) * (1.0 / (1UL << 53));
    }
}