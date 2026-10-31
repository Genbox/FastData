using Genbox.FastData.Config.Analysis;

namespace Genbox.FastData.Frontend;

/// <summary>Maps an <see cref="AnalysisLevel" /> to the string-hash analysis configuration every frontend uses for it.</summary>
public static class AnalysisPresets
{
    /// <summary>Creates the analysis configuration for <paramref name="level" />, or <see langword="null" /> for <see cref="AnalysisLevel.Disabled" />.</summary>
    /// <param name="level">The analysis level.</param>
    /// <param name="deterministic">Whether to skip benchmarking and fix random seeds, so repeated runs select the same hash. Source generation needs this.</param>
    public static StringAnalyzerConfig? Create(AnalysisLevel level, bool deterministic = false)
    {
        StringAnalyzerConfig? config = level switch
        {
            AnalysisLevel.Disabled => null,
            AnalysisLevel.Fast => new StringAnalyzerConfig
            {
                BruteForceAnalyzerConfig = new BruteForceAnalyzerConfig { MaxAttempts = 1000 },
                GeneticAnalyzerConfig = new GeneticAnalyzerConfig { PopulationSize = 16, MaxGenerations = 8 },
                GPerfAnalyzerConfig = new GPerfAnalyzerConfig { MaxPositions = 64 }
            },
            AnalysisLevel.Balanced => new StringAnalyzerConfig(),
            AnalysisLevel.Aggressive => new StringAnalyzerConfig
            {
                BruteForceAnalyzerConfig = new BruteForceAnalyzerConfig { MaxAttempts = 157_464 },
                GeneticAnalyzerConfig = new GeneticAnalyzerConfig { PopulationSize = 64, MaxGenerations = 100 },
                GPerfAnalyzerConfig = new GPerfAnalyzerConfig { MaxPositions = 255 }
            },
            _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Unsupported analysis level.")
        };

        if (config == null || !deterministic)
            return config;

        return config with
        {
            BenchmarkIterations = 0,
            GeneticAnalyzerConfig = (config.GeneticAnalyzerConfig ?? GeneticAnalyzerConfig.Default) with { RandomSeed = 1 }
        };
    }
}