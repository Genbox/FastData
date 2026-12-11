using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Genbox.FastData.Analyzer.UI.Analysis;

namespace Genbox.FastData.Analyzer.UI.Benchmarking;

internal static class BenchmarkWorkloadGenerator
{
    public static GeneratedBenchmarkWorkload Generate(BenchmarkDataset dataset, BenchmarkWorkloadSpec workload)
    {
        Array keys = dataset.Keys;
        DeterministicRandom random = new DeterministicRandom(workload.Seed);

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
            TypeCode.Single => GenerateCore((float[])keys, dataset.DataType, workload, random, static (values, count, _) => CreateMissingFloatingPoint(values, count, static bits => BitConverter.Int32BitsToSingle(unchecked((int)bits))), CreateRandomFloatingPoint),
            TypeCode.Double => GenerateCore((double[])keys, dataset.DataType, workload, random, static (values, count, _) => CreateMissingFloatingPoint(values, count, static bits => BitConverter.Int64BitsToDouble(unchecked((long)bits))), CreateRandomFloatingPoint),
            TypeCode.String => GenerateCore((string[])keys, dataset.DataType, workload, random, static (values, count, _) => CreateMissingString(values, count), CreateRandomString),
            _ => throw new InvalidDataException($"Unsupported benchmark data type '{dataset.DataType}'.")
        };
    }

    private static GeneratedBenchmarkWorkload GenerateCore<T>(T[] keys,
                                                              TypeCode dataType,
                                                              BenchmarkWorkloadSpec workload,
                                                              DeterministicRandom random,
                                                              Func<T[], int, DeterministicRandom, T[]> createMissing,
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
                T[] queries = createMissing(keys, workload.QueryCount ?? keys.Length, random);

                if (queries.Length == 0)
                    return GeneratedBenchmarkWorkload.Unavailable($"No missing values exist in the finite {dataType} domain.");

                Shuffle(queries, random);
                return GeneratedBenchmarkWorkload.Available(queries, new bool[queries.Length]);
            }
            case BenchmarkWorkloadKind.Mixed:
                return CreateMixed(keys, dataType, workload, random, createMissing);
            case BenchmarkWorkloadKind.Random:
            {
                int queryCount = workload.QueryCount ?? BenchmarkLimits.DefaultQueryCount;
                T[] queries = createRandom(keys, queryCount, random);
                HashSet<T> existing = new HashSet<T>(keys);
                bool[] expected = new bool[queries.Length];

                for (int i = 0; i < queries.Length; i++)
                    expected[i] = existing.Contains(queries[i]);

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
                                                             Func<T[], int, DeterministicRandom, T[]> createMissing) where T : notnull
    {
        int queryCount = workload.QueryCount ?? BenchmarkLimits.DefaultQueryCount;
        int hitCount = (int)Math.Round(queryCount * workload.HitRatio, MidpointRounding.AwayFromZero);
        hitCount = Math.Clamp(hitCount, 0, queryCount);
        int missCount = queryCount - hitCount;
        T[] hits = CreateExistingSample(keys, hitCount, random);
        T[] misses = [];

        if (missCount > 0)
        {
            misses = createMissing(keys, missCount, random);

            if (misses.Length == 0)
                return GeneratedBenchmarkWorkload.Unavailable($"No missing values exist in the finite {dataType} domain.");
        }

        T[] queries = new T[queryCount];
        bool[] expected = new bool[queryCount];
        hits.CopyTo(queries, 0);
        expected.AsSpan(0, hitCount).Fill(true);
        misses.CopyTo(queries, hitCount);
        ShuffleTogether(queries, expected, random);
        return GeneratedBenchmarkWorkload.Available(queries, expected);
    }

    private static T[] CreateExistingSample<T>(T[] keys, int count, DeterministicRandom random)
    {
        T[] queries = new T[count];

        for (int i = 0; i < queries.Length; i++)
            queries[i] = keys[random.NextInt(keys.Length)];

        return queries;
    }

    private static void Shuffle<T>(T[] values, DeterministicRandom random)
    {
        for (int i = values.Length - 1; i > 0; i--)
        {
            int index = random.NextInt(i + 1);
            (values[i], values[index]) = (values[index], values[i]);
        }
    }

    private static void ShuffleTogether<T>(T[] values, bool[] expected, DeterministicRandom random)
    {
        for (int i = values.Length - 1; i > 0; i--)
        {
            int index = random.NextInt(i + 1);
            (values[i], values[index]) = (values[index], values[i]);
            (expected[i], expected[index]) = (expected[index], expected[i]);
        }
    }

    // Integers are mapped to an unsigned order-preserving domain so one sampler serves signed and unsigned types.
    private static ulong ToOrdered<T>(T value) where T : IBinaryInteger<T>, IMinMaxValue<T> => ulong.CreateTruncating(Int128.CreateTruncating(value) - Int128.CreateTruncating(T.MinValue));

    private static T FromOrdered<T>(ulong value) where T : IBinaryInteger<T>, IMinMaxValue<T> => T.CreateTruncating(Int128.CreateTruncating(value) + Int128.CreateTruncating(T.MinValue));

    private static T[] CreateMissingInteger<T>(T[] keys, int count, DeterministicRandom random) where T : IBinaryInteger<T>, IMinMaxValue<T>
    {
        ulong domainMaximum = ToOrdered(T.MaxValue);
        ulong[] ordered = new ulong[keys.Length];

        for (int i = 0; i < keys.Length; i++)
            ordered[i] = ToOrdered(keys[i]);

        List<MissingRange> interior = new List<MissingRange>();
        List<MissingRange> exterior = new List<MissingRange>(2);
        ulong interiorCount = 0;

        for (int i = 1; i < ordered.Length; i++)
        {
            ulong start = ordered[i - 1] + 1;
            ulong width = ordered[i] - start;
            if (width == 0)
                continue;

            interiorCount += width;
            interior.Add(new MissingRange(start, interiorCount));
        }

        ulong exteriorCount = ordered[0];
        if (exteriorCount > 0)
            exterior.Add(new MissingRange(0, exteriorCount));

        if (ordered[^1] < domainMaximum)
        {
            exteriorCount += domainMaximum - ordered[^1];
            exterior.Add(new MissingRange(ordered[^1] + 1, exteriorCount));
        }

        if (interiorCount == 0 && exteriorCount == 0)
            return [];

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
        return missing;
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

    private static T[] CreateMissingFloatingPoint<T>(T[] keys, int count, Func<ulong, T> fromBits) where T : IFloatingPointIeee754<T>
    {
        HashSet<T> existing = new HashSet<T>(keys);
        T[] missing = new T[count];
        ulong bits = 1;

        for (int i = 0; i < missing.Length; i++)
        {
            T candidate;
            do
                candidate = fromBits(bits++);
            while (!T.IsFinite(candidate) || existing.Contains(candidate));

            missing[i] = candidate;
        }

        return missing;
    }

    private static string[] CreateMissingString(string[] keys, int count)
    {
        HashSet<string> existing = new HashSet<string>(keys, StringComparer.Ordinal);
        string[] missing = new string[count];
        ulong suffix = 0;

        for (int i = 0; i < missing.Length; i++)
        {
            string candidate;

            do
                candidate = "__fastdata_missing_" + suffix++.ToInvariant("x16");
            while (!existing.Add(candidate));

            missing[i] = candidate;
        }

        return missing;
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
        double minimum = double.CreateChecked(keys.Min()!);
        double maximum = double.CreateChecked(keys.Max()!);
        T[] values = new T[count];

        for (int i = 0; i < values.Length; i++)
        {
            double ratio = random.NextDouble();
            T candidate = T.CreateTruncating(((1 - ratio) * minimum) + (ratio * maximum));
            values[i] = T.IsFinite(candidate) ? candidate : T.CreateTruncating(minimum);
        }

        return values;
    }

    private static string[] CreateRandomString(string[] keys, int count, DeterministicRandom random)
    {
        int[] scalarLengths = new int[keys.Length];
        List<Rune> observedScalars = new List<Rune>();
        int maximumScalarWidth = 1;

        for (int keyIndex = 0; keyIndex < keys.Length; keyIndex++)
        {
            using StringRuneEnumerator scalars = keys[keyIndex].EnumerateRunes();

            foreach (Rune scalar in scalars)
            {
                observedScalars.Add(scalar);
                scalarLengths[keyIndex]++;
                maximumScalarWidth = Math.Max(maximumScalarWidth, scalar.Utf16SequenceLength);
            }
        }

        // Select lengths first so the complete query payload is admitted before allocating any query strings.
        // A scalar can occupy two UTF-16 units even when it was sampled from a shorter source key.
        int[] queryLengths = new int[count];
        int maximumQueryLength = 0;
        long characterCount = 0;

        for (int i = 0; i < queryLengths.Length; i++)
        {
            int scalarCount = scalarLengths[random.NextInt(scalarLengths.Length)];
            queryLengths[i] = scalarCount;
            maximumQueryLength = Math.Max(maximumQueryLength, scalarCount);
            characterCount += (long)scalarCount * maximumScalarWidth;

            if (characterCount > BenchmarkLimits.MaximumGeneratedQueryByteCount / sizeof(char))
                throw new InvalidDataException($"The generated string queries exceed the conservative {BenchmarkLimits.MaximumGeneratedQueryByteCount:N0}-byte UTF-16 payload limit. Reduce the query count or key lengths.");
        }

        string[] values = new string[count];
        char[] buffer = new char[maximumQueryLength * maximumScalarWidth];

        for (int i = 0; i < values.Length; i++)
        {
            int length = 0;

            for (int scalarIndex = 0; scalarIndex < queryLengths[i]; scalarIndex++)
                length += observedScalars[random.NextInt(observedScalars.Count)].EncodeToUtf16(buffer.AsSpan(length));

            values[i] = new string(buffer, 0, length);
        }

        return values;
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct MissingRange(ulong Start, ulong CumulativeCount);

    private sealed class DeterministicRandom(ulong seed)
    {
        private ulong _state = seed;

        public ulong NextUInt64()
        {
            unchecked
            {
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