using System.Globalization;
using System.Numerics;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Internal;
using Genbox.FastData.Internal.Pgm;
using Genbox.FastData.Internal.Structures;

namespace Genbox.FastData.Tests;

// The expected values come from the upstream implementations, or from an independent model for the Bloom filter. See Vectors/README.md.
public class StructureVectorTests
{
    public static TheoryData<string> GetPgmTypes() => ["u8", "i8", "u16", "i16", "u32", "i32", "u64", "i64", "f32", "f64"];

    private static void CheckPgm<T>(string[] line) where T : INumber<T>, IMinMaxValue<T>
    {
        int epsilon = int.Parse(line[2], CultureInfo.InvariantCulture);
        int epsilonRecursive = int.Parse(line[3], CultureInfo.InvariantCulture);
        T[] keys = [.. VectorFile.Keys(line[4]).Select(FromSpecification<T>)];
        PgmContext<T, byte> context = new PgmStructure<T, byte>(epsilon, epsilonRecursive).Create(keys, default);

        Assert.Equal(line[5], string.Join(',', context.LevelsOffsets));
        Assert.Equal(line[6], string.Join(',', context.Segments.Select(static x => string.Create(CultureInfo.InvariantCulture, $"{Coordinate(x.Key)}:{BitConverter.SingleToUInt32Bits(x.Slope):X8}:{x.Intercept}"))));

        foreach (string query in line[7].Split(','))
        {
            string[] parts = query.Split(':');
            T key = FromCoordinate<T>(parts[0]);
            int segment = context.SegmentCount - 1;
            while (segment > 0 && context.Segments[segment].Key > key)
                segment--;

            Assert.Equal(parts[1], Math.Min(context.Segments[segment].Evaluate(key), context.Segments[segment + 1].Intercept).ToString(CultureInfo.InvariantCulture));
        }
    }

    // Floating-point keys are listed by their bits, and upstream indexes their ordered integer coordinates.
    private static T FromSpecification<T>(ulong value) where T : INumber<T>
    {
        if (typeof(T) == typeof(float))
            return T.CreateChecked(BitConverter.UInt32BitsToSingle((uint)value));

        return typeof(T) == typeof(double) ? T.CreateChecked(BitConverter.UInt64BitsToDouble(value)) : T.CreateTruncating(value);
    }

    private static T FromCoordinate<T>(string text) where T : INumber<T> => typeof(T) == typeof(float) || typeof(T) == typeof(double) ? NumericPrediction.FloatingKey<T>(ulong.Parse(text, CultureInfo.InvariantCulture)) : T.Parse(text, CultureInfo.InvariantCulture);

    private static string Coordinate<T>(T key) where T : INumber<T>
    {
        if (typeof(T) != typeof(float) && typeof(T) != typeof(double))
            return key.ToString(null, CultureInfo.InvariantCulture);

        // The sentinel follows every key, and is infinity rather than a coordinate.
        return T.IsPositiveInfinity(key) ? Text(ulong.MaxValue) : Text(NumericPrediction.Coordinate(key));
    }

    private static string ToHex(ulong[] words) => words.Length == 0 ? "-" : string.Join(',', words.Select(static x => x.ToString("X", CultureInfo.InvariantCulture)));

    private static string Text(ulong value) => value.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void BloomFilterCreate_ModelHashes_MatchesWords()
    {
        foreach (string[] line in VectorFile.Read("Structures.txt", "bloom"))
        {
            ulong[] keys = VectorFile.Keys(line[1]);
            BloomFilterContext context = new BloomFilterStructure<ulong, byte>(HashData.FromHashCodes(keys, 1, false, false, 0, TestContext.Current.CancellationToken)).Create(keys, default);
            Assert.Equal(line[2], ToHex(context.BitSet));
        }
    }

    // The cells differ from upstream, because FastData removes the two other edges of a peeled key in ascending order while upstream sometimes removes them
    // in descending order. Any peeling order gives a valid table, so the cells upstream reads for a key must combine to that key's index.
    [Fact]
    public void ConstMapCreate_UpstreamHashes_ResolvesKeysThroughUpstreamSlots()
    {
        foreach (string[] line in VectorFile.Read("Structures.txt", "constmap"))
        {
            ulong[] keys = VectorFile.Keys(line[1]);
            ConstMapContext<ulong, byte>? context = new ConstMapStructure<ulong, byte>(HashData.FromHashCodes(keys, 1, false, false, 0, TestContext.Current.CancellationToken)).Create(keys, default);

            if (string.Equals(line[2], "none", StringComparison.Ordinal))
            {
                Assert.Null(context);
                continue;
            }

            Assert.NotNull(context);
            Assert.Equal(string.Join(' ', line[2..6]), string.Create(CultureInfo.InvariantCulture, $"{context.Seed} {context.SegmentLength} {context.SegmentCountLength} {context.Data.Length}"));

            string[] slots = line[6].Split(',');
            for (int i = 0; i < slots.Length; i++)
                Assert.Equal((uint)i, slots[i].Split(':').Aggregate(0U, (value, slot) => value ^ context.Data[int.Parse(slot, CultureInfo.InvariantCulture)]));
        }
    }

    [Fact]
    public void EliasFanoCreate_UpstreamKeys_MatchesUpperLowerAndSamples()
    {
        foreach (string[] line in VectorFile.Read("Structures.txt", "ef"))
        {
            long[] keys = [.. VectorFile.Keys(line[1]).Select(static x => unchecked((long)x))];
            EliasFanoContext context = new EliasFanoStructure<long, byte>(keys[0], keys[^1], 128).Create(keys, default);

            Assert.Equal(line[2], context.LowerBitCount.ToString(CultureInfo.InvariantCulture));
            Assert.Equal(line[3], ToHex(context.UpperBits));
            Assert.Equal(line[4], ToHex(context.LowerBits));

            // The first sample is where the search starts, not the position of a zero.
            Assert.All(context.SamplePositions.Take(1), static x => Assert.Equal(0, x));
            Assert.Equal(line[5], context.SamplePositions.Length <= 1 ? "-" : string.Join(',', context.SamplePositions.Skip(1)));
        }
    }

    [Fact]
    public void HybleCreate_UpstreamHashes_MatchesSeedDisplacementsAndPositions()
    {
        foreach (string[] line in VectorFile.Read("Structures.txt", "hyble"))
        {
            ulong[] keys = VectorFile.Keys(line[1]);
            HybleContext<ulong, byte>? context = new HybleStructure<ulong, byte>(HashData.FromHashCodes(keys, 1, false, false, 0, TestContext.Current.CancellationToken), false).Create(keys, default, TestContext.Current.CancellationToken);

            if (string.Equals(line[2], "none", StringComparison.Ordinal))
            {
                Assert.Null(context);
                continue;
            }

            Assert.NotNull(context);
            Dictionary<ulong, ulong> positions = [];

            for (int i = context.Data.Length - 1; i >= 0; i--)
            {
                // Empty slots repeat the first key with a sentinel instead of its hash.
                if (context.Data[i].Value == unchecked(context.Data[i].Key * context.Seed))
                    positions.Add(context.Data[i].Key, (ulong)i);
            }

            ulong hash = 14695981039346656037;
            foreach (ulong key in keys)
                hash = unchecked((hash ^ positions[key]) * 1099511628211);

            Assert.Equal(string.Join(' ', line[2..]), string.Create(CultureInfo.InvariantCulture, $"{context.Seed} {context.ApproxRange} {context.Data.Length} {string.Join(',', context.Displacements)} {hash}"));
        }
    }

    [Theory]
    [MemberData(nameof(GetPgmTypes))]
    public void PgmCreate_UpstreamKeys_MatchesSegmentsAndPositions(string type)
    {
        Action<string[]> check = type switch
        {
            "u8" => CheckPgm<byte>,
            "i8" => CheckPgm<sbyte>,
            "u16" => CheckPgm<ushort>,
            "i16" => CheckPgm<short>,
            "u32" => CheckPgm<uint>,
            "i32" => CheckPgm<int>,
            "u64" => CheckPgm<ulong>,
            "i64" => CheckPgm<long>,
            "f32" => CheckPgm<float>,
            _ => CheckPgm<double>
        };

        string[][] lines = [.. VectorFile.Read("Structures.txt", "pgm").Where(x => string.Equals(x[1], type, StringComparison.Ordinal))];
        Assert.NotEmpty(lines);
        Assert.All(lines, check);
    }

    [Fact]
    public void RrrCreate_UpstreamKeys_MatchesClassesPointersAndOffsets()
    {
        foreach (string[] line in VectorFile.Read("Structures.txt", "rrr"))
        {
            long[] keys = [.. VectorFile.Keys(line[1]).Select(static x => unchecked((long)x))];
            RrrBitVectorContext context = new RrrBitVectorStructure<long, byte>(keys, allowMasks: false).Create(keys, default);

            // Upstream stores every superblock, so compare the occupied ones by number.
            IEnumerable<string> superblocks = Enumerable.Range(0, context.Classes.Length)
                                                        .Where(i => context.Classes[i] != 0)
                                                        .Select(i => string.Create(CultureInfo.InvariantCulture, $"{(context.IsSparse ? context.SparseIndices[i] : (ulong)i)}:{context.Classes[i]:X}:{context.Pointers[i]}"));

            Assert.Equal(line[2], string.Join(',', superblocks));
            Assert.Equal(line[3], ToHex(context.Offsets));
        }
    }
}