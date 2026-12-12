using System.Text;
using Genbox.FastData.Config;
using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal;
using Genbox.FastData.Internal.Analysis;
using Genbox.FastData.Internal.Analysis.Analyzers;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Internal.Analysis.Properties;
using Genbox.FastData.Internal.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using static Genbox.FastData.Internal.Analysis.KeyAnalyzer;

namespace Genbox.FastData.Tests;

public class ProjectionAnalyzerTests
{
    [Fact]
    public void GetCandidates_FirstReadSeparatesKeys_UsesOneRead()
    {
        Candidate[] candidates = GetCandidates(["alpha", "bravo", "delta", "gamma"]);

        ProjectionStringHash hash = GetHash(candidates[0]);
        Assert.Equal([new ProjectionRead(Alignment.Left, 0, 4)], hash.Reads);
        Assert.False(hash.IncludeLength);
        Assert.Equal(ProjectionFinalizer.None, hash.Finalizer);
        Assert.Equal(0, candidates.Min(static candidate => candidate.Collisions));
    }

    [Fact]
    public void GetCandidates_SharedPrefix_ReadsWhereKeysDiffer()
    {
        Candidate[] candidates = GetCandidates(["commonprefix_a", "commonprefix_b", "commonprefix_c", "commonprefix_d"]);

        ProjectionStringHash hash = GetHash(candidates[0]);
        Assert.Equal([new ProjectionRead(Alignment.Left, 6, 8)], hash.Reads);
        Assert.Equal([new LengthLessThanEarlyExit(14)], hash.GetMandatoryExits());
    }

    [Fact]
    public void GetCandidates_DistinctLengths_UsesLengthOnly()
    {
        Candidate[] candidates = GetCandidates(["aa", "aaa", "aaaa"]);

        ProjectionStringHash hash = GetHash(candidates[0]);
        Assert.Empty(hash.Reads);
        Assert.True(hash.IncludeLength);
        Assert.Empty(hash.GetMandatoryExits());
    }

    [Fact]
    public void GetCandidates_OnlySuffixDiffers_UsesRightAlignedRead()
    {
        string[] data = [new string('a', 10) + "X", new string('a', 20) + "Y", new string('a', 30) + "Z"];

        Candidate[] candidates = GetCandidates(data, new ProjectionAnalyzerConfig { IncludeLength = false });

        ProjectionStringHash hash = GetHash(candidates[0]);
        Assert.Equal([new ProjectionRead(Alignment.Right, 0, 8)], hash.Reads);
        Assert.False(hash.IncludeLength);
    }

    [Fact]
    public void GetCandidates_NoSingleReadSeparatesKeys_CombinesTwoReads()
    {
        string[] data = ["XaaaaaaabbbbbbbM", "XaaaaaaabbbbbbbN", "YaaaaaaabbbbbbbM", "YaaaaaaabbbbbbbN"];

        Candidate[] candidates = GetCandidates(data);

        ProjectionStringHash hash = GetHash(candidates[0]);
        Assert.Equal([new ProjectionRead(Alignment.Left, 0, 8), new ProjectionRead(Alignment.Left, 8, 8)], hash.Reads.Order(Comparer<ProjectionRead>.Create(static (a, b) => a.Offset.CompareTo(b.Offset))));
        Assert.Equal(data.Length, GetHashCodes(candidates[0], data, Encoding.ASCII).Distinct().Count());
        Assert.Equal(0, candidates.Min(static candidate => candidate.Collisions));
    }

    [Fact]
    public void GetCandidates_MaxReadsTooLow_ReturnsBestEffortCandidate()
    {
        string[] data = ["XaaaaaaabbbbbbbM", "XaaaaaaabbbbbbbN", "YaaaaaaabbbbbbbM", "YaaaaaaabbbbbbbN"];

        Candidate[] candidates = GetCandidates(data, new ProjectionAnalyzerConfig { MaxReads = 1, IncludeWholeInput = false });

        Assert.Single(GetHash(candidates[0]).Reads);
        Assert.All(candidates, static candidate => Assert.True(candidate.Collisions >= 2));
    }

    [Fact]
    public void GetCandidates_ManyKeys_KeepsHashCodesDistinct()
    {
        string[] data = Enumerable.Range(0, 2000).Select(static i => $"item-{i:D5}-suffix").ToArray();

        Candidate[] candidates = GetCandidates(data);

        Assert.All(candidates, candidate => Assert.Equal(data.Length, GetHashCodes(candidate, data, Encoding.ASCII).Distinct().Count()));
    }

    [Fact]
    public void GetCandidates_IgnoreCase_HashesFoldedInputEqually()
    {
        Candidate[] candidates = GetCandidates(["Alpha", "BRAVO", "delta"], ignoreCase: true);

        foreach (Candidate candidate in candidates)
            Assert.Equal(GetHashCodes(candidate, ["ALPHA", "bravo", "DELTA"], Encoding.ASCII), GetHashCodes(candidate, ["alpha", "BRAVO", "delta"], Encoding.ASCII));
    }

    [Fact]
    public void GetCandidates_Utf16_ReadsWholeCodeUnits()
    {
        Candidate[] candidates = GetCandidates(["alpha", "bravo", "delta"], encoding: GeneratorEncoding.Utf16CodeUnits);

        ProjectionStringHash hash = GetHash(candidates[0]);
        ProjectionRead read = Assert.Single(hash.Reads);
        Assert.Equal(0, read.Offset % 2);
        Assert.Equal(8, read.Size);
        Assert.Equal([new LengthLessThanEarlyExit((read.Offset + read.Size) / 2)], hash.GetMandatoryExits());
        Assert.Equal(3, GetHashCodes(candidates[0], ["alpha", "bravo", "delta"], Encoding.Unicode).Distinct().Count());
    }

    [Fact]
    public void IsAppropriate_NoReadsAndNoLength_ReturnsFalse()
    {
        string[] data = ["a", "bb"];
        StringKeyProperties props = GetStringProperties(data, false, GeneratorEncoding.AsciiBytes, token: TestContext.Current.CancellationToken);
        ProjectionAnalyzer analyzer = new ProjectionAnalyzer(props, new ProjectionAnalyzerConfig { MaxReads = 0, IncludeLength = false, IncludeWholeInput = false }, new Simulator(data, GeneratorEncoding.AsciiBytes));

        Assert.False(analyzer.IsAppropriate());
    }

    [Fact]
    public void GetBestHash_CostModel_IsDeterministic()
    {
        string[] data = Enumerable.Range(0, 200).Select(static i => $"key{i:D4}value").ToArray();
        StringKeyProperties props = GetStringProperties(data, false, GeneratorEncoding.AsciiBytes, token: TestContext.Current.CancellationToken);
        StringAnalyzerConfig config = new StringAnalyzerConfig
        {
            Selection = StringHashSelection.CostModel,
            ProjectionAnalyzerConfig = new ProjectionAnalyzerConfig(),
            GeneticAnalyzerConfig = null
        };

        Candidate first = HashBenchmark.GetBestHash(data, props, config, NullLoggerFactory.Instance, GeneratorEncoding.AsciiBytes, true, false, StructureSettings.Default, token: TestContext.Current.CancellationToken);
        Candidate second = HashBenchmark.GetBestHash(data, props, config, NullLoggerFactory.Instance, GeneratorEncoding.AsciiBytes, true, false, StructureSettings.Default, token: TestContext.Current.CancellationToken);

        Assert.Equal(HashPrinter.Print(first.Program), HashPrinter.Print(second.Program));
        Assert.Equal(first.StringHash.Name, second.StringHash.Name);
    }

    [Fact]
    public void Generate_ProjectionOnly_UsesProjectionHashAndLengthExit()
    {
        string[] keys = ["commonprefix_a", "commonprefix_b", "commonprefix_c", "commonprefix_d"];
        StringDataConfig config = new StringDataConfig
        {
            StructureTypeOverride = StructureType.HashTable,
            StringAnalyzerConfig = new StringAnalyzerConfig
            {
                IncludeDefaultHash = false,
                Selection = StringHashSelection.CostModel,
                ProjectionAnalyzerConfig = new ProjectionAnalyzerConfig(),
                PositionLengthAnalyzerConfig = null,
                BruteForceAnalyzerConfig = null,
                GeneticAnalyzerConfig = null,
                GPerfAnalyzerConfig = null
            }
        };

        CapturingGenerator generator = new CapturingGenerator();
        StringGenerationResult result = FastDataGenerator.Generate(keys, config, generator);

        StringGeneratorConfig generatorConfig = Assert.IsType<StringGeneratorConfig>(generator.Config);
        Assert.NotNull(generatorConfig.HashInfo);
        Assert.Equal("ProjectionStringHash", result.StringHashName);
        Assert.Contains(generatorConfig.EarlyExits.Exits, static exit => exit is LengthNotEqualEarlyExit { Value: 14 } or LengthLessThanEarlyExit { Value: >= 14 });
    }

    [Fact]
    public void GetCandidates_ReadsCannotSeparateSimilarLengths_AddsCoveringReads()
    {
        string[] data = ["XaaaaaaabbbbbbbM", "XaaaaaaabbbbbbbN", "YaaaaaaabbbbbbbM", "YaaaaaaabbbbbbbN"];

        Candidate[] candidates = GetCandidates(data, new ProjectionAnalyzerConfig { MaxReads = 1 });

        Candidate[] covering = candidates.Where(static candidate => candidate.StringHash is ProjectionStringHash { Reads.Length: 2 }).ToArray();
        Assert.NotEmpty(covering);

        foreach (Candidate candidate in covering)
        {
            ProjectionStringHash hash = GetHash(candidate);
            Assert.Equal([new ProjectionRead(Alignment.Left, 0, 8), new ProjectionRead(Alignment.Left, 8, 8)], hash.Reads);
            Assert.False(hash.IncludeLength);
            Assert.Equal(data.Length, GetHashCodes(candidate, data, Encoding.ASCII).Distinct().Count());
        }
    }

    [Fact]
    public void GetCandidates_ReadsCannotSeparateVaryingLengths_CoverIncludesLength()
    {
        // The keys differ only at byte 8 or in length, and one read from either end of the 9-byte minimum cannot see both.
        string[] data = ["aaaaaaaaXaa", "aaaaaaaaYaa", "aaaaaaaaXaaa", "aaaaaaaaaaa", "aaaaaaaaa"];

        Candidate[] candidates = GetCandidates(data, new ProjectionAnalyzerConfig { MaxReads = 1, IncludeLength = false });

        Candidate covering = Assert.Single(candidates, static candidate => candidate.StringHash is ProjectionStringHash { IncludeLength: true, Finalizer: ProjectionFinalizer.None });
        Assert.Equal([new ProjectionRead(Alignment.Left, 0, 8), new ProjectionRead(Alignment.Right, 0, 8)], GetHash(covering).Reads);
        Assert.Equal(data.Length, GetHashCodes(covering, data, Encoding.ASCII).Distinct().Count());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GetCandidates_ReadsCannotSeparateWideLengthRange_AddsWholeInputHash(bool ignoreCase)
    {
        string[] data = GetWideRangeKeys();

        Candidate[] candidates = GetCandidates(data, ignoreCase: ignoreCase);

        Candidate wholeInput = Assert.Single(candidates, static candidate => candidate.StringHash is WholeInputStringHash);
        Assert.Empty(wholeInput.StringHash.GetMandatoryExits());
        Assert.Equal(data.Length, GetHashCodes(wholeInput, data, Encoding.ASCII).Distinct().Count());

        if (ignoreCase)
            Assert.Equal(GetHashCodes(wholeInput, data.Select(static key => key.ToUpperInvariant()).ToArray(), Encoding.ASCII), GetHashCodes(wholeInput, data.Select(static key => key.ToLowerInvariant()).ToArray(), Encoding.ASCII));
    }

    [Fact]
    public void GetCandidates_IncludeWholeInputFalse_OmitsWholeInputHash()
    {
        Candidate[] candidates = GetCandidates(GetWideRangeKeys(), new ProjectionAnalyzerConfig { IncludeWholeInput = false });

        Assert.DoesNotContain(candidates, static candidate => candidate.StringHash is WholeInputStringHash);
    }

    // One short key keeps the fixed reads to a single byte at either end, while the long keys differ only in the middle.
    private static string[] GetWideRangeKeys()
    {
        string[] keys = new string[9];
        keys[0] = "k";

        for (int i = 1; i < keys.Length; i++)
            keys[i] = "k" + new string('a', 40) + (char)('A' + i) + new string('a', 40);

        return keys;
    }

    private static Candidate[] GetCandidates(string[] data, ProjectionAnalyzerConfig? config = null, GeneratorEncoding encoding = GeneratorEncoding.AsciiBytes, bool ignoreCase = false)
    {
        StringKeyProperties props = GetStringProperties(data, ignoreCase, encoding, token: TestContext.Current.CancellationToken);
        Simulator sim = new Simulator(data, encoding);
        ProjectionAnalyzer analyzer = new ProjectionAnalyzer(props, config ?? new ProjectionAnalyzerConfig(), sim, ignoreCase);

        Assert.True(analyzer.IsAppropriate());

        Candidate[] candidates = analyzer.GetCandidates(data).ToArray();
        Assert.NotEmpty(candidates);
        return candidates;
    }

    private static ProjectionStringHash GetHash(Candidate candidate) => Assert.IsType<ProjectionStringHash>(candidate.StringHash);

    private static ulong[] GetHashCodes(Candidate candidate, string[] data, Encoding encoding)
    {
        StringHashFunc function = candidate.GetHashFunc();
        ulong[] hashCodes = new ulong[data.Length];

        for (int i = 0; i < data.Length; i++)
        {
            byte[] bytes = encoding.GetBytes(data[i]);
            hashCodes[i] = function(bytes, bytes.Length);
        }

        return hashCodes;
    }

    private sealed class CapturingGenerator(GeneratorEncoding encoding = GeneratorEncoding.AsciiBytes) : ICodeGenerator
    {
        public GeneratorConfigBase? Config { get; private set; }
        public GeneratorEncoding Encoding => encoding;

        public string Generate<TKey, TValue>(GeneratorConfigBase genCfg, IContext context)
        {
            Config = genCfg;
            return string.Empty;
        }
    }
}