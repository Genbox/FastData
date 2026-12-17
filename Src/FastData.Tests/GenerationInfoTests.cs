using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Internal;

namespace Genbox.FastData.Tests;

public class GenerationInfoTests
{
    [Theory]
    [InlineData(StructureType.Array)]
    [InlineData(StructureType.BinarySearch)]
    [InlineData(StructureType.BitSet)]
    [InlineData(StructureType.BloomFilter)]
    [InlineData(StructureType.EliasFano)]
    public void AnalysisDescribesGeneratedMembershipStorage(StructureType structure)
    {
        int[] keys = [1, 65, 130, 194, 256];
        GenerationInfo<int> info = FastDataGenerator.Analyze(keys, new NumericDataConfig { StructureTypeOverride = structure, AllowApproximation = structure == StructureType.BloomFilter });
        CapturingGenerator generator = new CapturingGenerator();
        GenerationResult result = FastDataGenerator.Generate(info, generator, TestContext.Current.CancellationToken);

        Assert.Same(info, result.Info);
        Assert.Equal(structure, info.Structure);
        Assert.Equal(keys.Length, info.Dimensions["items"]);
        Assert.False(info.MemoryUsage.IsEstimate);
        Assert.True(info.SupportedFeatures.HasFlag(StructureCapability.Membership));
        Assert.Equal(structure == StructureType.BloomFilter, info.IsApproximate);
        long bytes = generator.Context!.GetOverheadBytes();
        if (generator.Context is ArrayContext<int, byte> or BinarySearchContext<int, byte>)
            bytes += keys.Length * sizeof(int);

        Assert.Equal(bytes, info.MemoryUsage.EstimatedDataBytes);
        Assert.Equal(bytes, info.MemoryUsage.Components.Sum(x => x.Bytes ?? 0));
    }

    [Fact]
    public void CandidatesShareAnalysisAndRetainTheirOwnDecisions()
    {
        int[] keys = [1, 65, 130, 194, 256];
        GenerationInfo<int> array = FastDataGenerator.Analyze(keys, new NumericDataConfig { StructureTypeOverride = StructureType.Array });
        GenerationInfo<int> hash = FastDataGenerator.Analyze(array, StructureType.HashTable, token: TestContext.Current.CancellationToken);
        GenerationInfo<int> bitmap = FastDataGenerator.Analyze(array, StructureType.BitSet, token: TestContext.Current.CancellationToken);
        Assert.Null(array.HashFunction);
        Assert.NotNull(hash.HashFunction);
        Assert.Same(hash, FastDataGenerator.Analyze(bitmap, StructureType.HashTable, token: TestContext.Current.CancellationToken));
        Assert.Equal(StructureType.Array, array.Structure);
    }

    [Fact]
    public void GenerationReusesHashExpressionsAndConstructedTables()
    {
        GenerationInfo<string> info = FastDataGenerator.Analyze(new[] { "alpha", "bravo", "charlie" }, new StringDataConfig { StructureTypeOverride = StructureType.HashTable }, GeneratorEncoding.Utf16CodeUnits, TestContext.Current.CancellationToken);
        CapturingGenerator first = new CapturingGenerator();
        CapturingGenerator second = new CapturingGenerator();
        FastDataGenerator.Generate(info, first, TestContext.Current.CancellationToken);
        FastDataGenerator.Generate(info, second, TestContext.Current.CancellationToken);
        StringGeneratorConfig firstConfig = Assert.IsType<StringGeneratorConfig>(first.Configuration);
        StringGeneratorConfig secondConfig = Assert.IsType<StringGeneratorConfig>(second.Configuration);
        Assert.Same(firstConfig.HashInfo, secondConfig.HashInfo);
        Assert.Same(first.Context, second.Context);
        GenerationInfo<string> compact = FastDataGenerator.Analyze(info, StructureType.HashTableCompact, token: TestContext.Current.CancellationToken);
        CapturingGenerator third = new CapturingGenerator();
        FastDataGenerator.Generate(compact, third, TestContext.Current.CancellationToken);
        Assert.Same(firstConfig.HashInfo, Assert.IsType<StringGeneratorConfig>(third.Configuration).HashInfo);
    }

    [Fact]
    public void AnalysisOwnsKeysAndRetainsConfiguredCapacity()
    {
        int[] keys = [3, 1, 1, 2];
        NumericDataConfig config = new NumericDataConfig { StructureTypeOverride = StructureType.Array, ThrowOnDuplicates = false };
        GenerationInfo<int> info = FastDataGenerator.Analyze(keys, config);
        keys[0] = 100;
        NumericDataConfig largerConfig = config with { StructureTypeOverride = StructureType.HashTable, StructureSettings = config.StructureSettings with { HashTableCapacityFactor = 100f } };
        GenerationInfo<int> larger = FastDataGenerator.Analyze(new[] { 1, 2, 3 }, largerConfig);
        GenerationInfo<int> hash = FastDataGenerator.Analyze(info, StructureType.HashTable, token: TestContext.Current.CancellationToken);
        Assert.Equal(new[] { 1, 2, 3 }, info.Keys);
        Assert.Equal(3, hash.Dimensions["entries"]);
        Assert.Equal(3, hash.Dimensions["buckets"]);
        Assert.Equal(300, larger.Dimensions["buckets"]);
        CapturingGenerator generator = new CapturingGenerator();
        FastDataGenerator.Generate(info, generator, TestContext.Current.CancellationToken);
        Assert.Equal(new[] { 1, 2, 3 }, Assert.IsType<ArrayContext<int, byte>>(generator.Context).Keys.ToArray());
    }

    [Fact]
    public void GenerationObservesCancellationWhileConstructingAndRetriesAfterwards()
    {
        GenerationInfo<int> info = FastDataGenerator.Analyze(new[] { 1, 2, 3 }, new NumericDataConfig { StructureTypeOverride = StructureType.Array });
        GenerationInfo<int> hyble = FastDataGenerator.Analyze(info, StructureType.Hyble, token: TestContext.Current.CancellationToken);
        using CancellationTokenSource cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        CapturingGenerator generator = new CapturingGenerator();
        Assert.Throws<OperationCanceledException>(() => FastDataGenerator.Generate(hyble, generator, cancelled.Token));
        Assert.Null(generator.Context);

        FastDataGenerator.Generate(hyble, generator, TestContext.Current.CancellationToken);
        Assert.NotNull(generator.Context);
    }

    [Fact]
    public void NumericStructuresShareDefaultHashAnalysisAndSeparateBloomHashing()
    {
        GenerationInfo<int> info = FastDataGenerator.Analyze(new[] { 1, 2, 3 }, new NumericDataConfig { StructureTypeOverride = StructureType.Array, AllowApproximation = true });
        GenerationInfo<int> table = FastDataGenerator.Analyze(info, StructureType.HashTable, token: TestContext.Current.CancellationToken);
        GenerationInfo<int> bloom = FastDataGenerator.Analyze(info, StructureType.BloomFilter, token: TestContext.Current.CancellationToken);
        NumericAnalysis<int> analysis = Assert.IsType<NumericAnalysis<int>>(info.Analysis);
        Assert.Same(analysis, table.Analysis);
        Assert.Same(analysis, bloom.Analysis);
        NumericHashAnalysis hash = analysis.Hashes[StructureType.HashTable];
        foreach (StructureType structure in new[] { StructureType.HashTableCompact, StructureType.HashTablePerfect, StructureType.Hyble, StructureType.ConstMap })
            Assert.Same(hash, analysis.Hashes[structure]);

        NumericHashAnalysis bloomHash = analysis.Hashes[StructureType.BloomFilter];
        Assert.NotSame(hash, bloomHash);
        Assert.Equal("64-bit avalanche", bloomHash.Name);
    }

    [Fact]
    public void StringStructuresShareDefaultHashAnalysisAndKeepSpecializedHashes()
    {
        GenerationInfo<string> info = FastDataGenerator.Analyze(new[] { "alpha", "bravo", "charlie" }, new StringDataConfig { StructureTypeOverride = StructureType.HashTable, AllowApproximation = true }, GeneratorEncoding.Utf16CodeUnits, TestContext.Current.CancellationToken);
        GenerationInfo<string> bloom = FastDataGenerator.Analyze(info, StructureType.BloomFilter, token: TestContext.Current.CancellationToken);
        GenerationInfo<string> constMap = FastDataGenerator.Analyze(info, StructureType.ConstMap, token: TestContext.Current.CancellationToken);
        StringAnalysis analysis = Assert.IsType<StringAnalysis>(info.Analysis);
        Assert.Same(analysis, bloom.Analysis);
        Assert.Same(analysis, constMap.Analysis);
        StringHashAnalysis hash = analysis.Hashes[StructureType.HashTable];
        foreach (StructureType structure in new[] { StructureType.HashTableCompact, StructureType.HashTablePerfect, StructureType.Hyble })
            Assert.Same(hash, analysis.Hashes[structure]);

        StringHashAnalysis bloomHash = analysis.Hashes[StructureType.BloomFilter];
        StringHashAnalysis constMapHash = analysis.Hashes[StructureType.ConstMap];
        Assert.NotSame(hash, bloomHash);
        Assert.NotSame(hash, constMapHash);
        Assert.NotSame(bloomHash, constMapHash);
        Assert.Equal("DJB2-XOR with avalanche", bloomHash.Info.Name);
        Assert.Equal("xxHash64", constMapHash.Info.Name);
    }

    [Fact]
    public void AnalysisSelectsTheSameStructureAsDirectGeneration()
    {
        string[][] stringSets = [["alpha", "bravo", "charlie"], ["a", "bb", "ccc", "dddd", "eeeee", "ffffff", "ggggggg", "hhhhhhhh"], Enumerable.Range(0, 1000).Select(x => "key" + x).ToArray()];

        foreach (string[] keys in stringSets)
        {
            StringDataConfig config = new StringDataConfig();
            GenerationInfo<string> info = FastDataGenerator.Analyze(keys, config, GeneratorEncoding.Utf16CodeUnits, TestContext.Current.CancellationToken);
            Assert.Equal(FastDataGenerator.Generate(keys, config, new CapturingGenerator()).StructureType, info.Structure);
            FastDataGenerator.Generate(info, new CapturingGenerator(), TestContext.Current.CancellationToken);
        }

        int[][] numericSets = [[1, 2, 3], [1, 65, 130, 194, 256], [5, 1000, 70000, 9000000, 123456789], Enumerable.Range(0, 1000).Select(x => x * 7).ToArray()];

        foreach (int[] keys in numericSets)
        {
            NumericDataConfig config = new NumericDataConfig();
            GenerationInfo<int> info = FastDataGenerator.Analyze(keys, config);
            Assert.Equal(FastDataGenerator.Generate(keys, config, new CapturingGenerator()).StructureType, info.Structure);
            FastDataGenerator.Generate(info, new CapturingGenerator(), TestContext.Current.CancellationToken);
        }
    }

    private sealed class CapturingGenerator(GeneratorEncoding encoding = GeneratorEncoding.Utf16CodeUnits) : ICodeGenerator
    {
        internal IContext? Context { get; private set; }
        internal GeneratorConfigBase? Configuration { get; private set; }
        public GeneratorEncoding Encoding => encoding;

        public string Generate<TKey, TValue>(GeneratorConfigBase genCfg, IContext context)
        {
            Context = context;
            Configuration = genCfg;
            return string.Empty;
        }
    }
}