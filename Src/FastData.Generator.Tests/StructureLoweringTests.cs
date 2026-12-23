using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generator.Execution;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Tests.Code;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Interop;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generator.Tests;

public class StructureLoweringTests
{
    private static IrLiteral StoredValue(FastDataProgram lookup, int slot)
    {
        LookupValues storage = lookup.Contract.Values!;
        IrArrayLiteralBase array = (IrArrayLiteralBase)lookup.Program.Resolve(storage.DataId).Value;
        IrLiteral value = array.ElementAt(slot);
        return storage.FieldId is {} field ? ((IrRecordLiteral)value).Fields[field.Value] : value;
    }

    [Theory]
    [InlineData(63, 0)]
    [InlineData(64, 1)]
    public void Generate_BitSetAroundWordBoundary_UsesArrayOnlyForMultipleWords(int offset, int arrayCount)
    {
        int[] keys = [-32, -32 + offset];
        PreparingGenerator generator = new PreparingGenerator();
        FastDataGenerator.Generate(keys, new NumericDataConfig { StructureTypeOverride = StructureType.BitSet }, generator);
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));

        Assert.Equal(arrayCount, lookup.Program.Data.Count(static data => data.Name == "bitset"));
        Assert.Equal(new IrI32Literal(0), interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI32Literal(keys[0])));
        Assert.Equal(new IrI32Literal(offset), interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI32Literal(keys[1])));
        Assert.Equal(new IrI32Literal(-1), interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI32Literal(keys[1] - 1)));
    }

    [Fact]
    public void Find_BloomFilter_FindsEveryKeyWithFewFalsePositives()
    {
        int[] keys = Enumerable.Range(-512, 1024).Select(static key => key * 1024).ToArray();
        PreparingGenerator generator = new PreparingGenerator(builtins: IrBuiltins.Required);
        FastDataGenerator.Generate(keys, new NumericDataConfig { StructureTypeOverride = StructureType.BloomFilter, EarlyExitConfig = new EarlyExitConfig { Disabled = true }, AllowApproximation = true }, generator);
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));

        foreach (int key in keys)
            Assert.True(((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI32Literal(key))).Value >= 0);

        int falsePositives = Enumerable.Range(-512, 1024).Count(key => ((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI32Literal((key * 1024) + 1))).Value >= 0);
        Assert.InRange(falsePositives, 0, keys.Length / 10);
    }

    [Fact]
    public void Find_BloomFilterProbeOutsideHashRange_ReturnsMiss()
    {
        int[] keys = [1, 2];
        EarlyExitConfig earlyExits = EarlyExitConfig.Default with { MinItemCount = 0 };
        earlyExits = earlyExits.WithoutEarlyExit(typeof(ValueLessThanEarlyExit<>))
                               .WithoutEarlyExit(typeof(ValueGreaterThanEarlyExit<>))
                               .WithoutEarlyExit(typeof(ValueBitMaskEarlyExit))
                               .WithoutEarlyExit(typeof(ValueLowByteBitmapEarlyExit));

        PreparingGenerator generator = new PreparingGenerator();
        NumericGenerationResult generated = FastDataGenerator.Generate(keys, new NumericDataConfig { StructureTypeOverride = StructureType.BloomFilter, AllowApproximation = true, EarlyExitConfig = earlyExits }, generator);
        Assert.Equal(nameof(HashOutOfRangeEarlyExit), Assert.Single(generated.EarlyExits));
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));

        bool Find(int key) => ((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI32Literal(key))).Value >= 0;

        Assert.All(keys, key => Assert.True(Find(key)));

        // These three keys all pass the Bloom probes. Only 38 hashes inside the stored range.
        Assert.True(Find(38));
        Assert.False(Find(1155));
        Assert.False(Find(2458));
    }

    [Theory]
    [InlineData(GeneratorEncoding.Utf8Bytes, false)]
    [InlineData(GeneratorEncoding.Utf16CodeUnits, false)]
    [InlineData(GeneratorEncoding.Utf8Bytes, true)]
    [InlineData(GeneratorEncoding.Utf16CodeUnits, true)]
    public void Find_BloomFilterWithStringKeys_FindsEncodedAndFoldedKeys(GeneratorEncoding encoding, bool ignoreCase)
    {
        string[] keys = ignoreCase ? ["ALPHA", "Bravo", "Charlie"] : ["alpha", "café", "日本語", "😀"];
        PreparingGenerator generator = new PreparingGenerator(encoding, IrBuiltins.Required);
        FastDataGenerator.Generate(keys, new StringDataConfig { AllowApproximation = true, IgnoreCase = ignoreCase, EarlyExitConfig = new EarlyExitConfig { Disabled = true } }, generator);
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));
        foreach (string key in keys)
            Assert.True(((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, new IrStringLiteral(ignoreCase ? key.ToLowerInvariant() : key))).Value >= 0);
    }

    [Theory]
    [InlineData(StructureType.Array)]
    [InlineData(StructureType.BinarySearch)]
    [InlineData(StructureType.BinarySearchInterpolation)]
    [InlineData(StructureType.BloomFilter)]
    [InlineData(StructureType.Conditional)]
    [InlineData(StructureType.HashTable)]
    [InlineData(StructureType.HashTableCompact)]
    [InlineData(StructureType.HashTablePerfect)]
    [InlineData(StructureType.Hyble)]
    [InlineData(StructureType.ConstMap)]
    [InlineData(StructureType.Pgm)]
    [InlineData(StructureType.SingleValue)]
    public void Find_FloatingPointKeys_RejectsNaNAndKeysOutsideRange(StructureType structure)
    {
        double[] keys = structure == StructureType.SingleValue ? [2] : [-3.5, -1, 0, 2.25, 7, 100];
        double[] misses = [double.NaN, -double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.MaxValue, double.MinValue, -4.5, 101];

        foreach (bool disabled in new[] { true, false })
        {
            NumericDataConfig config = new NumericDataConfig { StructureTypeOverride = structure, AllowApproximation = structure == StructureType.BloomFilter, EarlyExitConfig = new EarlyExitConfig { Disabled = disabled } };
            PreparingGenerator doubles = new PreparingGenerator();
            FastDataGenerator.Generate(keys, config, doubles);
            PreparingGenerator singles = new PreparingGenerator();
            FastDataGenerator.Generate(keys.Select(static key => (float)key).ToArray(), config, singles);

            foreach (double miss in misses)
            {
                Assert.Equal(-1, Find(doubles.Lookup.Lookup, IrClrConverter.FromValue(miss)));
                Assert.Equal(-1, Find(singles.Lookup.Lookup, IrClrConverter.FromValue((float)miss)));
            }

            foreach (double key in keys)
            {
                Assert.True(Find(doubles.Lookup.Lookup, IrClrConverter.FromValue(key)) >= 0);
                Assert.True(Find(singles.Lookup.Lookup, IrClrConverter.FromValue((float)key)) >= 0);
            }
        }

        static int Find(FastDataProgram lookup, IrLiteral key) => ((IrI32Literal)new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program)).Invoke(lookup.Contract.FindFunctionId, key)).Value;
    }

    [Theory]
    [InlineData(GeneratorEncoding.Utf8Bytes, StructureType.BinarySearch)]
    [InlineData(GeneratorEncoding.Utf16CodeUnits, StructureType.BinarySearch)]
    [InlineData(GeneratorEncoding.Utf8Bytes, StructureType.HashTable)]
    [InlineData(GeneratorEncoding.Utf16CodeUnits, StructureType.HashTable)]
    [InlineData(GeneratorEncoding.Utf8Bytes, StructureType.KeyLength)]
    [InlineData(GeneratorEncoding.Utf16CodeUnits, StructureType.KeyLength)]
    public void Find_FoldedStringKeys_ReturnsStoredValues(GeneratorEncoding encoding, StructureType structure)
    {
        string[] keys = structure == StructureType.KeyLength ? ["A", "bC", "_DE", "fGhI"] : ["A", "Z", "[", "_", "Bc", "HELLO"];
        int[] values = Enumerable.Range(0, keys.Length).ToArray();
        PreparingGenerator generator = new PreparingGenerator(encoding, IrBuiltins.Required);
        FastDataGenerator.GenerateKeyed(keys, values, new StringDataConfig { StructureTypeOverride = structure, EarlyExitConfig = new EarlyExitConfig { Disabled = true }, IgnoreCase = true }, generator);
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));

        for (int i = 0; i < keys.Length; i++)
        {
            int slot = ((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, new IrStringLiteral(keys[i].ToLowerInvariant()))).Value;
            Assert.True(slot >= 0);
            Assert.Equal(new IrI32Literal(i), StoredValue(lookup, slot));
        }

        foreach (string miss in new[] { "B", "", "abcdefg" })
            Assert.Equal(new IrI32Literal(-1), interpreter.Invoke(lookup.Contract.FindFunctionId, new IrStringLiteral(miss)));
    }

    [Theory]
    [InlineData(GeneratorEncoding.Utf8Bytes)]
    [InlineData(GeneratorEncoding.Utf16CodeUnits)]
    public void FindAndEnumerate_KeyLengthBuckets_ReturnsKeyValuePairs(GeneratorEncoding encoding)
    {
        string[] keys = ["todo", "cafés", "é", "à", "desk"];
        int[] values = [10, 20, 30, 40, 50];
        PreparingGenerator generator = new PreparingGenerator(encoding, IrBuiltins.Required);
        StringGenerationResult generated = FastDataGenerator.GenerateKeyed(keys, values, new StringDataConfig(), generator);
        Assert.Equal(StructureType.KeyLengthBuckets, generated.StructureType);
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));

        int Find(string key) => ((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, new IrStringLiteral(key))).Value;

        Assert.Equal(new[] { "à", "é", "desk", "todo", "cafés" }.Select(key => new IrStringLiteral(key)), lookup.Contract.Enumeration!.EnumerateKeys(interpreter));
        for (int i = 0; i < keys.Length; i++)
            Assert.Equal(new IrI32Literal(values[i]), StoredValue(lookup, Find(keys[i])));

        Assert.Equal(-1, Find("taco"));
        Assert.Equal(-1, Find("xyz"));
        Assert.Equal(-1, Find("abcdefgh"));
    }

    [Fact]
    public void Generate_IgnoreCaseWithoutLetters_UsesOrdinalLookup()
    {
        string[] keys = ["[42]", "<37>", "19:28"];
        StringDataConfig config = new StringDataConfig { StructureTypeOverride = StructureType.HashTable };
        PreparingGenerator ordinal = new PreparingGenerator();
        PreparingGenerator ignoreCase = new PreparingGenerator();

        FastDataGenerator.Generate(keys, config, ordinal);
        FastDataGenerator.Generate(keys, config with { IgnoreCase = true }, ignoreCase);

        FastDataProgram lookup = ignoreCase.Lookup.Lookup;
        Assert.Equal(ordinal.Lookup.Lookup.Program.Callables.Count, lookup.Program.Callables.Count);
        Assert.DoesNotContain(lookup.Program.Callables.OfType<IrExternalFunction>(), static x => x.Symbol == IrBuiltins.GetSymbol(IrBuiltinOperation.TextEqualsAtAsciiIgnoreCase));

        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));
        int Find(string key) => ((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, new IrStringLiteral(key))).Value;
        Assert.All(keys, key => Assert.True(Find(key) >= 0));
        Assert.Equal(-1, Find("{42]"));
        Assert.Equal(-1, Find("[4Z]"));
    }

    [Theory]
    [InlineData(StructureType.Range)]
    [InlineData(StructureType.EliasFano)]
    [InlineData(StructureType.RrrBitVector)]
    [InlineData(StructureType.BitSet)]
    public void Find_MembershipStructure_FindsOnlyStoredKeys(StructureType structure)
    {
        int[] keys = [-7, -6, -5, 1, 8, 9, 30];
        PreparingGenerator generator = new PreparingGenerator(builtins: IrBuiltins.Required);
        FastDataGenerator.Generate(keys, new NumericDataConfig { StructureTypeOverride = structure, EarlyExitConfig = new EarlyExitConfig { Disabled = true } }, generator);
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));

        foreach (int key in keys)
            Assert.True(((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI32Literal(key))).Value >= 0);

        foreach (int key in new[] { -8, -4, 0, 7, 10, 31 })
            Assert.Equal(new IrI32Literal(-1), interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI32Literal(key)));
    }

    [Theory]
    [InlineData(StructureType.Array)]
    [InlineData(StructureType.BinarySearch)]
    [InlineData(StructureType.BinarySearchInterpolation)]
    [InlineData(StructureType.BitSet)]
    [InlineData(StructureType.Conditional)]
    [InlineData(StructureType.HashTable)]
    [InlineData(StructureType.HashTableCompact)]
    [InlineData(StructureType.HashTablePerfect)]
    [InlineData(StructureType.Hyble)]
    [InlineData(StructureType.ConstMap)]
    [InlineData(StructureType.Pgm)]
    [InlineData(StructureType.SingleValue)]
    public void FindAndEnumerate_NumericKeyValuePairs_ReturnsStoredValues(StructureType structure)
    {
        int[] keys = structure switch
        {
            StructureType.SingleValue => [2],
            StructureType.Array or StructureType.BinarySearch => [8, 1, 26, 2, 98, 17, 91, 16, 3, 18, 32, 11, 60, 52, 72],
            _ => [1, 2, 3, 8]
        };

        string[] values = keys.Select(key => $"value{key}").ToArray();
        PreparingGenerator generator = new PreparingGenerator();
        FastDataGenerator.GenerateKeyed(keys, values, new NumericDataConfig { StructureTypeOverride = structure, EarlyExitConfig = new EarlyExitConfig { Disabled = true } }, generator);
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));

        for (int i = 0; i < keys.Length; i++)
        {
            int slot = ((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI32Literal(keys[i]))).Value;
            Assert.True(slot >= 0);
            Assert.Equal(new IrStringLiteral(values[i]), StoredValue(lookup, slot));
        }

        Assert.Equal(new IrI32Literal(-1), interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI32Literal(0)));
        Assert.Equal(new IrI32Literal(-1), interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI32Literal(4)));

        LookupEnumeration enumeration = lookup.Contract.Enumeration!;
        IrLiteral[] actualKeys = enumeration.EnumerateKeys(interpreter).ToArray();
        Assert.Equal(keys.Order(), actualKeys.Cast<IrI32Literal>().Select(key => key.Value).Order());
        Assert.Equal(actualKeys.Cast<IrI32Literal>().Select(key => new IrStringLiteral($"value{key.Value}")), enumeration.EnumerateValues(interpreter));
    }

    // Windows larger than the data used to overflow the emitted I32 bounds.
    [Theory]
    [InlineData(int.MaxValue, 4)]
    [InlineData(int.MaxValue - 3, 4)]
    [InlineData(1, int.MaxValue)]
    [InlineData(int.MaxValue, int.MaxValue)]
    public void Find_PgmWithVeryLargeEpsilon_FindsOnlyStoredKeys(int epsilon, int epsilonRecursive)
    {
        int[] keys = Enumerable.Range(1, 200).Select(static i => i * i * 3).ToArray();
        PreparingGenerator generator = new PreparingGenerator();
        FastDataGenerator.Generate(keys, new NumericDataConfig { StructureTypeOverride = StructureType.Pgm, StructureSettings = StructureSettings.Default with { PgmEpsilon = epsilon, PgmEpsilonRecursive = epsilonRecursive } }, generator);
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));

        foreach (int key in keys)
        {
            Assert.True(Find(key) >= 0);
            Assert.Equal(-1, Find(key + 1));
        }

        int Find(int key) => ((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI32Literal(key))).Value;
    }

    [Fact]
    public void EnumerateKeys_RangeStructure_ReturnsEveryKeyInOrder()
    {
        int[] keys = [-7, -6, -5, 1, 8, 9, 30];
        PreparingGenerator generator = new PreparingGenerator(builtins: IrBuiltins.Required);
        FastDataGenerator.Generate(keys, new NumericDataConfig { StructureTypeOverride = StructureType.Range, EarlyExitConfig = new EarlyExitConfig { Disabled = true } }, generator);
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));

        Assert.Equal(keys.Select(key => new IrI32Literal(key)), lookup.Contract.Enumeration!.EnumerateKeys(interpreter));
    }

    [Theory]
    [InlineData(2f)]
    [InlineData(1.5f)]
    public void Find_KeyMatchingEmptySlotFiller_ReturnsMiss(float factor)
    {
        long[] keys = factor > 1.5f ? [-1, 1, 2] : [-1, 1, 2, 3];
        NumericDataConfig config = new NumericDataConfig { StructureTypeOverride = StructureType.HashTablePerfect, EarlyExitConfig = new EarlyExitConfig { Disabled = true } };
        config = config with { StructureSettings = config.StructureSettings with { HashTableCapacityFactor = factor } };
        PreparingGenerator generator = new PreparingGenerator(builtins: IrBuiltins.Required);
        FastDataGenerator.Generate(keys, config, generator);
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));

        HashSet<int> slots = new HashSet<int>();

        foreach (long key in keys)
        {
            int slot = ((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI64Literal(key))).Value;
            Assert.True(slot >= 0);
            Assert.True(slots.Add(slot));
        }

        Assert.Equal(new IrI32Literal(-1), interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI64Literal(0)));
    }

    [Fact]
    public void Find_SparseRrrOverFullUnsignedRange_FindsOnlyStoredKeys()
    {
        ulong[] keys = [0, 14, 15, 1UL << 63, ulong.MaxValue];
        PreparingGenerator generator = new PreparingGenerator(builtins: IrBuiltins.Required);
        FastDataGenerator.Generate(keys, new NumericDataConfig { StructureTypeOverride = StructureType.RrrBitVector, EarlyExitConfig = new EarlyExitConfig { Disabled = true } }, generator);
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));
        foreach (ulong key in keys)
            Assert.Equal(new IrI32Literal(0), interpreter.Invoke(lookup.Contract.FindFunctionId, new IrU64Literal(key)));

        foreach (ulong key in new ulong[] { 1, 13, 16, (1UL << 63) - 1, ulong.MaxValue - 1 })
            Assert.Equal(new IrI32Literal(-1), interpreter.Invoke(lookup.Contract.FindFunctionId, new IrU64Literal(key)));
    }

    // Enough irregular keys for several buckets, segment levels, select samples and values that span two words.
    [Theory]
    [InlineData(StructureType.EliasFano)]
    [InlineData(StructureType.RrrBitVector)]
    [InlineData(StructureType.Hyble)]
    [InlineData(StructureType.ConstMap)]
    [InlineData(StructureType.Pgm)]
    public void Find_IrregularKeys_FindsExactlyStoredKeys(StructureType structure)
    {
        long[] keys = [.. Enumerable.Range(-300, 600).Select(static i => (long)i), .. Enumerable.Range(1, 1500).Select(static i => 1000 + ((long)i * i * 37) + (i % 7))];
        HashSet<long> stored = [.. keys];
        NumericDataConfig config = new NumericDataConfig
        {
            StructureTypeOverride = structure,
            EarlyExitConfig = new EarlyExitConfig { Disabled = true },
            StructureSettings = StructureSettings.Default with { PgmEpsilon = 1, PgmEpsilonRecursive = 1 }
        };

        PreparingGenerator generator = new PreparingGenerator();
        FastDataGenerator.Generate(keys, config, generator);
        FastDataProgram lookup = generator.Lookup.Lookup;
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));

        foreach (long key in keys.SelectMany(static key => new[] { key - 1, key, key + 1 }).Append(long.MinValue).Append(long.MaxValue))
            Assert.Equal(stored.Contains(key), ((IrI32Literal)interpreter.Invoke(lookup.Contract.FindFunctionId, new IrI64Literal(key))).Value >= 0);
    }
}