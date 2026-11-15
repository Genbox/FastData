using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Internal.Enums;

namespace Genbox.FastData.Tests;

public sealed class HashCostTests
{
    private static readonly ProjectionRead[] OneRead = [new ProjectionRead(Alignment.Left, 0, 8)];

    [Fact]
    public void LoopCostGrowsWithInputLength()
    {
        double shortInput = HashCost.Estimate(DefaultStringHash.ASCIIInstance.GetProgram(), 8);
        double longInput = HashCost.Estimate(DefaultStringHash.ASCIIInstance.GetProgram(), 64);

        Assert.True(longInput > shortInput * 4);
    }

    [Fact]
    public void FixedReadIsCheaperThanHashingTheWholeInput()
    {
        double projection = HashCost.Estimate(Projection(ProjectionFinalizer.None).GetProgram(), 8);
        double wholeInput = HashCost.Estimate(DefaultStringHash.ASCIIInstance.GetProgram(), 8);

        Assert.True(projection < wholeInput);
    }

    [Fact]
    public void StrongerFinalizersCostMore()
    {
        double none = HashCost.Estimate(Projection(ProjectionFinalizer.None).GetProgram(), 8);
        double xorShift = HashCost.Estimate(Projection(ProjectionFinalizer.XorShift, 32).GetProgram(), 8);
        double multiplyFold = HashCost.Estimate(Projection(ProjectionFinalizer.MultiplyFold, 0x9E3779B97F4A7C15).GetProgram(), 8);
        double avalanche = HashCost.Estimate(Projection(ProjectionFinalizer.Avalanche).GetProgram(), 8);

        Assert.True(none < xorShift);
        Assert.True(xorShift < multiplyFold);
        double foldMultiplyFold = HashCost.Estimate(Projection(ProjectionFinalizer.FoldMultiplyFold, 0x9E3779B97F4A7C15).GetProgram(), 8);
        Assert.True(multiplyFold < foldMultiplyFold);
        Assert.True(foldMultiplyFold < avalanche);
    }

    [Fact]
    public void CostDoesNotDependOnInputLengthWithoutLoops()
    {
        ProjectionStringHash hash = Projection(ProjectionFinalizer.MultiplyFold, 0x9E3779B97F4A7C15);

        Assert.Equal(HashCost.Estimate(hash.GetProgram(), 8), HashCost.Estimate(hash.GetProgram(), 4096));
    }

    private static ProjectionStringHash Projection(ProjectionFinalizer finalizer, ulong parameter = 0) => new ProjectionStringHash(OneRead, false, ProjectionCombine.XorRotate, 0, finalizer, parameter, false, 1);
}