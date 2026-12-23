using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Internal.Enums;

namespace Genbox.FastData.Tests;

public sealed class HashCostTests
{
    private static readonly ProjectionRead[] OneRead = [new ProjectionRead(Alignment.Left, 0, 8)];

    [Fact]
    public void Estimate_ProgramWithoutLoops_IgnoresInputLength()
    {
        ProjectionStringHash hash = Projection(ProjectionFinalizer.MultiplyFold, 0x9E3779B97F4A7C15);

        Assert.Equal(HashCost.Estimate(hash.GetProgram(), 8), HashCost.Estimate(hash.GetProgram(), 4096));
    }

    [Fact]
    public void Estimate_FixedRead_CostsLessThanWholeInput()
    {
        double projection = HashCost.Estimate(Projection(ProjectionFinalizer.None).GetProgram(), 8);
        double wholeInput = HashCost.Estimate(DefaultStringHash.ASCIIInstance.GetProgram(), 8);

        Assert.True(projection < wholeInput);
    }

    [Fact]
    public void Estimate_ProgramWithLoop_GrowsWithInputLength()
    {
        HashProgram program = DefaultStringHash.ASCIIInstance.GetProgram();
        double bulk = HashCost.Estimate(program, 4);
        double oneTailByte = HashCost.Estimate(program, 5);
        double twoTailBytes = HashCost.Estimate(program, 6);
        double twoBlocks = HashCost.Estimate(program, 8);

        Assert.True(bulk < oneTailByte);
        Assert.True(oneTailByte < twoTailBytes);
        Assert.True(twoTailBytes < twoBlocks);
        Assert.Equal(oneTailByte - bulk, HashCost.Estimate(program, 9) - twoBlocks);
        Assert.True(HashCost.Estimate(program, 64) > twoBlocks * 4);
    }

    [Fact]
    public void Estimate_StrongerFinalizers_CostsMore()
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

    private static ProjectionStringHash Projection(ProjectionFinalizer finalizer, ulong parameter = 0) => new ProjectionStringHash(OneRead, false, ProjectionCombine.XorRotate, 0, finalizer, parameter, false, 1);
}