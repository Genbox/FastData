using Genbox.FastData.Config;
using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Internal;
using Genbox.FastData.Internal.Analysis;
using Genbox.FastData.Internal.Analysis.Analyzers;

namespace Genbox.FastData.Tests;

public sealed class HashBenchmarkTests
{
    private static readonly KeyValuePair<int, int>[] TwoTwoByteKeys = [new KeyValuePair<int, int>(2, 2)];

    [Fact]
    public void GetBestCandidateByCost_MisleadingSimulatedCounts_CountsCollisionsInFinalLayout()
    {
        // 'a' and 'c' share a bucket in a two-slot table, while 'a' and 'b' do not. The simulated counts claim the opposite.
        Candidate wholeInput = new Candidate(DefaultStringHash.ASCIIInstance, 1, 0);
        Candidate firstUnit = new Candidate(new PositionLengthStringHash([0], false, 1, 1, false), 0.1, 1);
        StructureSettings layout = StructureSettings.Default with { OptimizeHashTableBucketSize = false };

        Candidate separated = HashBenchmark.GetBestCandidateByCost([wholeInput, firstUnit], new Simulator(["ab", "bc"], GeneratorEncoding.AsciiBytes), TwoTwoByteKeys, 0, layout);
        Assert.Same(firstUnit, separated);

        Candidate claimedPerfect = new Candidate(new PositionLengthStringHash([0], false, 1, 1, false), 1, 0);
        Simulator colliding = new Simulator(["ab", "cd"], GeneratorEncoding.AsciiBytes);
        int wholeInputCollisions = colliding.Run(DefaultStringHash.ASCIIInstance).Collisions;
        Candidate selected = HashBenchmark.GetBestCandidateByCost([claimedPerfect, new Candidate(DefaultStringHash.ASCIIInstance, 0.1, 1)], colliding, TwoTwoByteKeys, 0, layout);

        Assert.Equal(wholeInputCollisions == 0, !ReferenceEquals(selected, claimedPerfect));
    }

    [Fact]
    public void GetBestCandidateByCost_EqualCollisions_ReturnsCheaperCandidate()
    {
        Simulator sim = new Simulator(["ab", "bc"], GeneratorEncoding.AsciiBytes);
        Candidate wholeInput = new Candidate(DefaultStringHash.ASCIIInstance, 1, 0);
        Candidate firstUnit = new Candidate(new PositionLengthStringHash([0], false, 1, 1, false), 0.1, 0);

        Candidate selected = HashBenchmark.GetBestCandidateByCost([wholeInput, firstUnit], sim, TwoTwoByteKeys, StringAnalyzerConfig.Default.CollisionTolerancePercent, null);

        Assert.Same(firstUnit, selected);
        Assert.True(firstUnit.Cost < wholeInput.Cost);
    }

    [Fact]
    public void GetBestCandidateByCost_CheaperCandidateWithMoreCollisions_ReturnsFewerCollisions()
    {
        Simulator sim = new Simulator(["ab", "bc"], GeneratorEncoding.AsciiBytes);
        Candidate wholeInput = new Candidate(DefaultStringHash.ASCIIInstance, 0.1, 0);
        Candidate firstUnit = new Candidate(new PositionLengthStringHash([0], false, 1, 1, false), 1, 1);

        Candidate selected = HashBenchmark.GetBestCandidateByCost([firstUnit, wholeInput], sim, TwoTwoByteKeys, StringAnalyzerConfig.Default.CollisionTolerancePercent, null);

        Assert.Same(wholeInput, selected);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(100, 106)]
    [InlineData(1_800, 4_997)]
    public void GetBestCandidate_PoorDistribution_ReturnsFewerCollisionsDespiteSpeedAndFitness(int fewerCollisions, int moreCollisions)
    {
        Candidate better = new Candidate(DefaultStringHash.ASCIIInstance, 0.4, fewerCollisions);
        Candidate faster = new Candidate(DefaultStringHash.ASCIIInstance, 0.9, moreCollisions) { Time = 1 };

        Candidate selected = HashBenchmark.GetBestCandidate([faster, better], Array.Empty<byte>(), 0, 1, StringAnalyzerConfig.Default.CollisionTolerancePercent);

        Assert.Same(better, selected);
        Assert.Equal(0, selected.Time);
    }

    [Theory]
    [InlineData(100, 0)]
    [InlineData(101, 1)]
    [InlineData(105, 5)]
    [InlineData(110, 10)]
    public void GetBestCandidate_SimilarDistribution_ReturnsFasterCandidate(int collisions, uint tolerancePercent)
    {
        Candidate slower = new Candidate(DefaultStringHash.ASCIIInstance, 0.9, 100) { Time = 20 };
        Candidate faster = new Candidate(DefaultStringHash.ASCIIInstance, 0.4, collisions) { Time = 1 };

        Candidate selected = HashBenchmark.GetBestCandidate([slower, faster], Array.Empty<byte>(), 0, 1, tolerancePercent);

        Assert.Same(faster, selected);
    }

    [Fact]
    public void GetBestCandidate_NoTiming_ReturnsFittestAmongFewestCollisions()
    {
        Candidate simpler = new Candidate(DefaultStringHash.ASCIIInstance, 0.9, 100);
        Candidate complex = new Candidate(DefaultStringHash.ASCIIInstance, 0.4, 100);
        Candidate colliding = new Candidate(DefaultStringHash.ASCIIInstance, 1, 200);

        Candidate selected = HashBenchmark.GetBestCandidate([complex, colliding, simpler], Array.Empty<byte>(), 0, 0, StringAnalyzerConfig.Default.CollisionTolerancePercent);

        Assert.Same(simpler, selected);
    }
}