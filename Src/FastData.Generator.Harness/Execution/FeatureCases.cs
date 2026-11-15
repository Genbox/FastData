using System.Numerics;
using Genbox.FastData.Config;
using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Library.Testing.Misc;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Generator.Harness.Execution;

internal static class FeatureCases
{
    private static readonly int[] RecursiveErrors = [0, 1, 65];
    private static readonly char[] PredictionChars = ['a', 'c', 'z'];
    private static readonly int[] HashLengths = [1, 3, 4, 7, 8, 15, 16, 17, 31, 32, 33, 63, 64, 65, 129];

    public static IEnumerable<HarnessCase> All()
    {
        foreach (StructureType structure in new[] { StructureType.Pgm, StructureType.BinarySearchInterpolation })
        {
            yield return Prediction(structure, new[] { long.MinValue, -1, 0, 1, long.MaxValue - 1 }, [-2, 2]);
            yield return Prediction(structure, new ulong[] { 0, 1, 1UL << 63, ulong.MaxValue - 1 }, [2UL, (1UL << 63) + 1]);
            yield return Prediction(structure, Enumerable.Range(0, 256).Select(i => (short)i).ToArray(), new short[] { -1, 256 });
            yield return Prediction(structure, new[] { double.MinValue, -double.Epsilon, 0, double.Epsilon, double.MaxValue }, [-1d, 1d], true);
            yield return Prediction(structure, new[] { float.MinValue, -100, -float.Epsilon, 0, float.Epsilon, 100, float.MaxValue }, [-0.5f, 1f], true);

            long[] wide = Enumerable.Range(0, 512).Select(i => long.MinValue + ((i / 16) * (long.MaxValue / 32)) + ((i % 16) * 2)).ToArray();
            yield return Prediction(structure, wide, [wide[100] + 1, wide[400] + 1, long.MaxValue]);

            double[] floating = Enumerable.Range(-256, 513).Select(i => i == 0 ? 0 : Math.CopySign(Math.Pow(1.1, Math.Abs(i)), i)).ToArray();
            yield return Prediction(structure, floating, [-0.5, 0.5, 1.05], true);
        }

        yield return Prediction(StructureType.BinarySearchInterpolation, PredictionChars, ['b', 'y']);

        int next = -500000;
        int[] irregular = Enumerable.Range(0, 1024).Select(i => next += 2 + ((i * 397) % 298)).ToArray();

        foreach (int recursive in RecursiveErrors)
            yield return new NumericHarnessCase<int, int>("PgmRecursive_" + recursive, StructureType.Pgm, irregular, irregular.Take(20).Select(k => k + 1).ToArray(), Enumerable.Range(0, irregular.Length).ToArray(), configuration: Numeric(StructureType.Pgm) with { StructureSettings = StructureSettings.Default with { PgmEpsilon = 1, PgmEpsilonRecursive = recursive } });

        foreach (bool reduction in new[] { false, true })
            yield return new NumericHarnessCase<byte, byte>("TypeReduction_" + reduction, StructureType.HashTable, [0, 1, byte.MaxValue], [2, 4], configuration: Numeric(StructureType.HashTable) with { TypeReductionEnabled = reduction });

        yield return new NumericHarnessCase<int, byte>("RoundedModulo", StructureType.HashTable, [0, 1, 2, 3, 4, 5, 6], [7, 8]);
        yield return new NumericHarnessCase<float, byte>("PositiveFloatHash", StructureType.HashTable, [1, 2, 3, 4, 5], [6]);
        yield return new NumericHarnessCase<double, byte>("PositiveDoubleHash", StructureType.HashTable, [1, 2, 3, 4, 5], [6]);
        yield return new NumericHarnessCase<float, byte>("FractionalFloat", StructureType.Array, [1.25f, 2.5f, 3.75f], [1.2f, 2.4f]);
        yield return new NumericHarnessCase<double, byte>("FractionalDouble", StructureType.Array, [1.23, 2.5, 3.75], [1.2, 2.4]);
        yield return new StringHarnessCase<byte>("EscapedText", StructureType.Array, ["quote\"key", "slash\\key", "line\nkey", "tab\tkey"], ["missing"]);
        yield return new StringHarnessCase<int>("SupplementaryText", StructureType.BinarySearch, ["z", "\U0001F600", "\uE000", "a", "prefix\U0001F600", "prefix\uE000", "m"], ["\uE001", "\U0001F601", "prefix\uE001", "absent"], [11, 22, 33, 44, 55, 66, 77]);
        yield return new StringHarnessCase<byte>("OrdinalText", StructureType.BinarySearch, ["Alpha", "bravo", "CHARLIE"], ["alpha", "BRAVO", "charlie", "delta"]);
        yield return new StringHarnessCase<int>("FoldedHyble", StructureType.Hyble, ["ALPHA-0001", "Bravo-0002", "CHARLIE-003", "Delta-0004", "ECHO-00005", "Foxtrot-006"], ["alpha-0002", "bravo-0003", "charlie-004"], [11, 22, 33, 44, 55, 66], true, Text(StructureType.Hyble) with { IgnoreCase = true });
        yield return new StringHarnessCase<byte>("HybleHashFilter", StructureType.Hyble, ["alpha-0001", "bravo-0002", "charlie-003", "delta-0004", "echo-00005", "foxtrot-006"], ["alpha-0002", "bravo-0003", "charlie-004"], configuration: Text(StructureType.Hyble));

        yield return Hash("Default", null);
        yield return Hash("PositionLength", new StringAnalyzerConfig
        {
            PositionLengthAnalyzerConfig = new PositionLengthAnalyzerConfig(),
            BruteForceAnalyzerConfig = null,
            GeneticAnalyzerConfig = null,
            GPerfAnalyzerConfig = null,
            BenchmarkIterations = 0
        });

        yield return Hash("BruteForce", new StringAnalyzerConfig
        {
            PositionLengthAnalyzerConfig = null,
            BruteForceAnalyzerConfig = new BruteForceAnalyzerConfig(),
            GeneticAnalyzerConfig = null,
            GPerfAnalyzerConfig = null,
            BenchmarkIterations = 0
        });

        yield return Hash("Genetic", new StringAnalyzerConfig
        {
            PositionLengthAnalyzerConfig = null,
            BruteForceAnalyzerConfig = null,
            GeneticAnalyzerConfig = new GeneticAnalyzerConfig { RandomSeed = 42 },
            GPerfAnalyzerConfig = null,
            BenchmarkIterations = 0
        });

        yield return Hash("GPerf", new StringAnalyzerConfig { PositionLengthAnalyzerConfig = null, BruteForceAnalyzerConfig = null, GeneticAnalyzerConfig = null, GPerfAnalyzerConfig = new GPerfAnalyzerConfig() });
        yield return Hash("Projection", Projection(new ProjectionAnalyzerConfig()));

        // Neither read separates the keys alone, so the hash combines two reads and needs a finalizer. The short miss must be rejected before the reads.
        string[] twoReads = ["XaaaaaaabbbbbbbM", "XaaaaaaabbbbbbbN", "YaaaaaaabbbbbbbM", "YaaaaaaabbbbbbbN"];
        yield return new StringHarnessCase<int>("StringHash_Projection_TwoReads", StructureType.HashTable, twoReads, ["ZaaaaaaabbbbbbbM", "XaaaaaaabbbbbbbO", "Xaaaaaaabbbbbbb", "short"], [11, 22, 33, 44], configuration: Text(StructureType.HashTable) with { StringAnalyzerConfig = Projection(new ProjectionAnalyzerConfig()) }, expectedHash: "Projection");

        // One read cannot separate the keys, so the analyzer falls back to reads that cover every byte.
        yield return new StringHarnessCase<int>("StringHash_Projection_Cover", StructureType.HashTable, twoReads, ["ZaaaaaaabbbbbbbM", "XaaaaaaabbbbbbbO", "Xaaaaaaabbbbbbb", "short"], [11, 22, 33, 44], configuration: Text(StructureType.HashTable) with { StringAnalyzerConfig = Projection(new ProjectionAnalyzerConfig { MaxReads = 1 }) }, expectedHash: "Projection");

        foreach (bool folded in new[] { false, true })
        {
            // One short key limits the fixed reads to a single byte at either end and the long keys differ only in the middle, so the whole input is hashed.
            string[] wide = Enumerable.Range(0, 9).Select(i => i == 0 ? "k" : "k" + new string('a', 40) + (char)('A' + i) + new string('a', 40)).ToArray();
            string[] wideAbsent = ["j", "kk", "k" + new string('a', 40) + "Z" + new string('a', 40), "k" + new string('a', 81)];
            yield return new StringHarnessCase<int>("StringHash_Projection_WholeInput_" + folded, StructureType.HashTable, wide, wideAbsent, Enumerable.Range(0, wide.Length).ToArray(), folded, Text(StructureType.HashTable) with { IgnoreCase = folded, StringAnalyzerConfig = Projection(new ProjectionAnalyzerConfig()) }, expectedHash: "Whole input");
        }

        foreach (bool folded in new[] { false, true })
        {
            // Only the end of the keys differs and the lengths vary, so the read is anchored to the end of the input.
            string[] suffixed = [new string('a', 10) + "Xq", new string('a', 20) + "Yq", new string('a', 30) + "Zq"];
            string[] absent = [new string('a', 10) + "Wq", new string('a', 21) + "Xr", "aXq", "a"];
            yield return new StringHarnessCase<int>("StringHash_Projection_RightAligned_" + folded, StructureType.HashTable, suffixed, absent, [11, 22, 33], folded, Text(StructureType.HashTable) with { IgnoreCase = folded, StringAnalyzerConfig = Projection(new ProjectionAnalyzerConfig { IncludeLength = false }) }, expectedHash: "Projection");
            yield return new StringHarnessCase<int>("StringHash_Projection_Length_" + folded, StructureType.HashTable, suffixed, absent, [11, 22, 33], folded, Text(StructureType.HashTable) with { IgnoreCase = folded, StringAnalyzerConfig = Projection(new ProjectionAnalyzerConfig { MaxReads = 0 }) }, expectedHash: "Projection");
        }

        foreach (bool folded in new[] { false, true })
        {
            string[] keys = HashLengths.Select(length => new string('A', length)).ToArray();
            yield return new StringHarnessCase<int>("StringHash_LongTail_" + folded, StructureType.HashTable, keys, keys.Select(key => key + "!").ToArray(), Enumerable.Range(0, keys.Length).ToArray(), folded, Text(StructureType.HashTable) with { IgnoreCase = folded }, expectedHash: "Default DJB2");
            yield return new StringHarnessCase<int>("StringHash_LongTail_ConstMap_" + folded, StructureType.ConstMap, keys, keys.Select(key => key + "!").ToArray(), Enumerable.Range(0, keys.Length).ToArray(), folded, Text(StructureType.ConstMap) with { IgnoreCase = folded }, expectedHash: "xxHash64");
        }

        foreach (StructureType structure in new[] { StructureType.Array, StructureType.Conditional, StructureType.HashTable, StructureType.Hyble })
        {
            yield return new NumericHarnessCase<int, string?>("Model_NullableStrings_" + structure, structure, [2, 5, 9], [3, 7], ["present", null, ""]);
            yield return new NumericHarnessCase<int, Person?>("Model_NullableRecords_" + structure, structure, [2, 5, 9], [3, 7], [new Person { Name = "first" }, null, new Person { Name = "last", Other = new Person { Age = 7 } }]);
        }

        yield return new NumericHarnessCase<int, Customer>("Model_NestedTypes", StructureType.Array, [2, 5], [3], [new Customer { Address = new Address { City = "Paris" } }, new Customer()]);
        yield return new NumericHarnessCase<int, object>("Model_Empty", StructureType.Array, [2, 5], [3], [new object(), new object()]);

        foreach (StructureType structure in new[] { StructureType.Array, StructureType.Conditional, StructureType.HashTable, StructureType.Hyble })
        {
            float[] singles = [0f, BitConverter.UInt32BitsToSingle(0x80000000), float.NaN, BitConverter.UInt32BitsToSingle(0x7FC00042), float.PositiveInfinity, float.NegativeInfinity, float.Epsilon, float.MaxValue];
            double[] doubles = [0d, BitConverter.UInt64BitsToDouble(0x8000000000000000), double.NaN, BitConverter.UInt64BitsToDouble(0x7FF8000000000042), double.PositiveInfinity, double.NegativeInfinity, double.Epsilon, double.MaxValue];
            yield return new NumericHarnessCase<int, float>("FloatingValues_Single_" + structure, structure, Enumerable.Range(0, singles.Length).ToArray(), [-1, singles.Length], singles);
            yield return new NumericHarnessCase<int, double>("FloatingValues_Double_" + structure, structure, Enumerable.Range(0, doubles.Length).ToArray(), [-1, doubles.Length], doubles);
        }

        foreach (int offset in new[] { 0, -1 })
        {
            foreach (bool folded in new[] { false, true })
            {
                string unitMatch = (offset, folded) switch { (0, true) => "Xray", (0, false) => "xray", (_, true) => "boX", _ => "box" };
                string fragmentMatch = (offset, folded) switch { (0, true) => "Prelude", (0, false) => "prefix", (_, true) => "EndSUF", _ => "endsuf" };
                yield return Exit(new UnitAtNotEqualEarlyExit('x', folded, offset), unitMatch, offset == 0 ? "Zulu" : "cargo", "NotEqual_" + offset + "_" + folded);
                yield return Exit(new UnitAtBitmapEarlyExit(0, (1UL << ('x' - 64)) | (1UL << ('y' - 64)), folded, offset), unitMatch, offset == 0 ? "bravo" : "cargo", "Bitmap_" + offset + "_" + folded);
                yield return Exit(new EqualsAtEarlyExit(offset == 0 ? "pre" : "suf", offset, folded), fragmentMatch, "ending", "Equals_" + offset + "_" + folded);
            }

            yield return Exit(new UnitAtLessThanEarlyExit('m', offset), offset == 0 ? "omega" : "jam", offset == 0 ? "alpha" : "gamma", "Less_" + offset);
            yield return Exit(new UnitAtGreaterThanEarlyExit('m', offset), offset == 0 ? "mango" : "ram", offset == 0 ? "zulu" : "cargo", "Greater_" + offset);
        }
    }

    private static EarlyExitCase<string> Exit(IEarlyExit exit, string accepted, string rejected, string name) => new EarlyExitCase<string>(new EarlyExitTestData<string>([exit], [accepted], [rejected], "Variant_" + name, BenchmarkWorkload.Mixed));

    private static HarnessCase<string, int> Hash(string name, StringAnalyzerConfig? analyzer) => new StringHarnessCase<int>("StringHash_" + name, StructureType.HashTable, ["test1", "test2"], ["test3", "absent"], [11, 22], configuration: Text(StructureType.HashTable) with { StringAnalyzerConfig = analyzer == null ? null : analyzer with { IncludeDefaultHash = false } }, expectedHash: name switch { "Default" => "Default DJB2", "PositionLength" => "Position/length", "BruteForce" => "Brute force", "GPerf" => "Gperf", _ => name });

    private static StringAnalyzerConfig Projection(ProjectionAnalyzerConfig config) => new StringAnalyzerConfig
    {
        IncludeDefaultHash = false,
        Selection = StringHashSelection.CostModel,
        ProjectionAnalyzerConfig = config,
        PositionLengthAnalyzerConfig = null,
        BruteForceAnalyzerConfig = null,
        GeneticAnalyzerConfig = null,
        GPerfAnalyzerConfig = null
    };

    private static NumericDataConfig Numeric(StructureType structure) => new NumericDataConfig { StructureTypeOverride = structure, EarlyExitConfig = EarlyExitConfig.Default with { Disabled = true } };

    private static StringDataConfig Text(StructureType structure) => new StringDataConfig { StructureTypeOverride = structure, StringAnalyzerConfig = null, EarlyExitConfig = EarlyExitConfig.Default with { Disabled = true } };

    private static HarnessCase<TKey, int> Prediction<TKey>(StructureType structure, TKey[] keys, TKey[] misses, bool negativeZero = false) where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
    {
        TKey[]? aliases = null;

        if (negativeZero)
        {
            aliases = (TKey[])keys.Clone();

            for (int i = 0; i < aliases.Length; i++)
            {
                if (aliases[i] is double number && number == 0)
                    aliases[i] = (TKey)(object)-0d;

                if (aliases[i] is float single && single == 0)
                    aliases[i] = (TKey)(object)-0f;
            }
        }

        return new NumericHarnessCase<TKey, int>("Prediction_" + structure + "_" + typeof(TKey).Name + "_" + keys.Length, structure, keys, misses, Enumerable.Range(0, keys.Length).ToArray(), configuration: Numeric(structure) with { StructureSettings = StructureSettings.Default with { PgmEpsilon = 4, PgmEpsilonRecursive = 1 } }, alternateKeys: aliases);
    }

    private sealed class Customer
    {
        public Address? Address { get; init; }
    }

    private sealed class Address
    {
        public string City { get; init; } = "";
    }
}