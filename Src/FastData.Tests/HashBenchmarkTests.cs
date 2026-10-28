using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Internal;
using Genbox.FastData.Internal.Analysis;

namespace Genbox.FastData.Tests;

public sealed class HashBenchmarkTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(100, 106)]
    [InlineData(1_800, 4_997)]
    public void SelectionRejectsPoorDistributionRegardlessOfSpeedAndFitness(int fewerCollisions, int moreCollisions)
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
    public void SelectionUsesSpeedAmongSimilarlyDistributedCandidates(int collisions, uint tolerancePercent)
    {
        Candidate slower = new Candidate(DefaultStringHash.ASCIIInstance, 0.9, 100) { Time = 20 };
        Candidate faster = new Candidate(DefaultStringHash.ASCIIInstance, 0.4, collisions) { Time = 1 };

        Candidate selected = HashBenchmark.GetBestCandidate([slower, faster], Array.Empty<byte>(), 0, 1, tolerancePercent);

        Assert.Same(faster, selected);
    }

    [Fact]
    public void SelectionWithoutTimingUsesFitnessAmongFewestCollisions()
    {
        Candidate simpler = new Candidate(DefaultStringHash.ASCIIInstance, 0.9, 100);
        Candidate complex = new Candidate(DefaultStringHash.ASCIIInstance, 0.4, 100);
        Candidate colliding = new Candidate(DefaultStringHash.ASCIIInstance, 1, 200);

        Candidate selected = HashBenchmark.GetBestCandidate([complex, colliding, simpler], Array.Empty<byte>(), 0, 0, StringAnalyzerConfig.Default.CollisionTolerancePercent);

        Assert.Same(simpler, selected);
    }
}