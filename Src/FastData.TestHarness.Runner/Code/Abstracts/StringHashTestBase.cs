using Genbox.FastData.Config;
using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using static Genbox.FastData.TestHarness.Runner.Code.VerifyHelper;

namespace Genbox.FastData.TestHarness.Runner.Code.Abstracts;

public abstract class StringHashTestBase
{
    protected abstract string HarnessName { get; }
    protected abstract ICodeGenerator Generator { get; }

    [Fact]
    public async Task DefaultStringHashSource()
    {
        StringDataConfig config = new StringDataConfig
        {
            StructureTypeOverride = StructureType.HashTable,
            StringAnalyzerConfig = null,
            EarlyExitConfig = EarlyExitConfig.Default with { Disabled = true }
        };

        string[] keys = ["test1", "test2"];
        string source = FastDataGenerator.Generate(keys, config, Generator).Source;

        await VerifyStringHashAsync(HarnessName, nameof(DefaultStringHashSource), source);
    }

    [Fact]
    public async Task BruteForceStringHashSource()
    {
        StringDataConfig config = new StringDataConfig
        {
            StructureTypeOverride = StructureType.HashTable,
            StringAnalyzerConfig = new StringAnalyzerConfig
            {
                BruteForceAnalyzerConfig = new BruteForceAnalyzerConfig(),
                GeneticAnalyzerConfig = null,
                GPerfAnalyzerConfig = null,
                BenchmarkIterations = 0
            },
            EarlyExitConfig = EarlyExitConfig.Default with { Disabled = true }
        };

        string[] keys = ["k0", "k2"];
        string source = FastDataGenerator.Generate(keys, config, Generator).Source;

        await VerifyStringHashAsync(HarnessName, nameof(BruteForceStringHashSource), source);
    }

    [Fact]
    public async Task GeneticStringHashSource()
    {
        StringDataConfig config = new StringDataConfig
        {
            StructureTypeOverride = StructureType.HashTable,
            StringAnalyzerConfig = new StringAnalyzerConfig
            {
                PositionLengthAnalyzerConfig = null,
                BruteForceAnalyzerConfig = null,
                GeneticAnalyzerConfig = new GeneticAnalyzerConfig { RandomSeed = 42 }, // We set the seed for stable runs
                GPerfAnalyzerConfig = null,
                BenchmarkIterations = 0 // We don't benchmark. Contributes to stability
            },
            EarlyExitConfig = EarlyExitConfig.Default with { Disabled = true }
        };

        string[] keys = ["test1", "test2"];
        string source = FastDataGenerator.Generate(keys, config, Generator).Source;

        await VerifyStringHashAsync(HarnessName, nameof(GeneticStringHashSource), source);
    }

    [Fact]
    public async Task GPerfStringHashSource()
    {
        StringDataConfig config = new StringDataConfig
        {
            StructureTypeOverride = StructureType.HashTable,
            StringAnalyzerConfig = new StringAnalyzerConfig
            {
                PositionLengthAnalyzerConfig = null,
                BruteForceAnalyzerConfig = null,
                GeneticAnalyzerConfig = null,
                GPerfAnalyzerConfig = new GPerfAnalyzerConfig()
            },
            EarlyExitConfig = EarlyExitConfig.Default with { Disabled = true }
        };

        string[] keys = ["test1", "test2"];
        string source = FastDataGenerator.Generate(keys, config, Generator).Source;

        await VerifyStringHashAsync(HarnessName, nameof(GPerfStringHashSource), source);
    }
}