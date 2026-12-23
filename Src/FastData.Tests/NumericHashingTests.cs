using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Tests;

public class NumericHashingTests
{
    [Fact]
    public void Compute_AvalancheHash_MatchesGeneratedProgram()
    {
        ulong[] keys = [0, 1, 0x123456789ABCDEF0, 0x8000000000000000, ulong.MaxValue];
        Func<ulong, ulong> generated = AvalancheNumericHash.Info.Program.CompileNumeric();
        ulong[] hashes = NumericHashing.Compute<ulong, AvalancheNumericHash>(keys, false, TestContext.Current.CancellationToken);
        Assert.Equal(keys.Select(generated), hashes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Compute_FloatingIdentityHash_NormalizesZeroOnlyWhenRequested(bool hasZero)
    {
        float[] singles = [-0.0f, 0.0f, 1.5f, -1.5f];
        double[] doubles = [-0.0d, 0.0d, 1.5d, -1.5d];
        Assert.Equal(new ulong[] { hasZero ? 0 : 0x80000000, 0, 0x3FC00000, 0xBFC00000 }, NumericHashing.Compute<float, DefaultNumericHash>(singles, hasZero, TestContext.Current.CancellationToken));
        Assert.Equal(new ulong[] { hasZero ? 0 : 0x8000000000000000, 0, 0x3FF8000000000000, 0xBFF8000000000000 }, NumericHashing.Compute<double, DefaultNumericHash>(doubles, hasZero, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Compute_SignedIntegerIdentityHash_PreservesBits()
    {
        int[] keys = [int.MinValue, -1, 0, int.MaxValue];
        ulong[] hashes = NumericHashing.Compute<int, DefaultNumericHash>(keys, true, TestContext.Current.CancellationToken);
        Assert.Equal(new ulong[] { 0xFFFFFFFF80000000, ulong.MaxValue, 0, int.MaxValue }, hashes);
    }
}