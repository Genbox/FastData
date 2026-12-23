using Genbox.FastData.Config.Analysis;

namespace Genbox.FastData.Frontend.Tests;

public class AnalysisPresetsTests
{
    [Fact]
    public void Create_BalancedLevel_ReturnsDefaultConfig() => Assert.Equal(new StringAnalyzerConfig(), AnalysisPresets.Create(AnalysisLevel.Balanced));

    [Theory]
    [InlineData(AnalysisLevel.Fast)]
    [InlineData(AnalysisLevel.Balanced)]
    [InlineData(AnalysisLevel.Aggressive)]
    public void Create_Deterministic_DisablesBenchmarksAndFixesSeed(AnalysisLevel level)
    {
        StringAnalyzerConfig normal = AnalysisPresets.Create(level)!;
        StringAnalyzerConfig deterministic = AnalysisPresets.Create(level, true)!;

        Assert.Equal(0, deterministic.BenchmarkIterations);
        Assert.Equal(1, deterministic.GeneticAnalyzerConfig!.RandomSeed);
        Assert.Equal(normal.GeneticAnalyzerConfig! with { RandomSeed = 1 }, deterministic.GeneticAnalyzerConfig);
        Assert.Equal(normal.BruteForceAnalyzerConfig, deterministic.BruteForceAnalyzerConfig);
        Assert.Equal(normal.GPerfAnalyzerConfig, deterministic.GPerfAnalyzerConfig);
    }

    [Fact]
    public void Create_DisabledLevel_ReturnsNull() => Assert.Null(AnalysisPresets.Create(AnalysisLevel.Disabled));

    [Fact]
    public void Create_UnknownLevel_ThrowsArgumentOutOfRangeException() => Assert.Throws<ArgumentOutOfRangeException>(() => AnalysisPresets.Create((AnalysisLevel)99));
}