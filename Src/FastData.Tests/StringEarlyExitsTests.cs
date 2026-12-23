using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits;
using Genbox.FastData.Generators.EarlyExits.Exits;
using Genbox.FastData.Internal.Analysis;
using Genbox.FastData.Internal.Analysis.Properties;

namespace Genbox.FastData.Tests;

public class StringEarlyExitsTests
{
    [Fact]
    public void GetExits_DisabledConfig_ReturnsEmpty()
    {
        string[] keys = ["alpha", "bravo", "charlie"];
        EarlyExitConfig cfg = EarlyExitConfig.Default with { Disabled = true };

        IEarlyExit[] exits = GetExits(keys, false, cfg);

        Assert.Empty(exits);
    }

    [Fact]
    public void GetExits_DisabledForStructure_ReturnsEmpty()
    {
        string[] keys = ["alpha", "bravo", "charlie"];
        EarlyExitConfig cfg = EarlyExitConfig.Default;
        cfg = cfg.WithoutStructure(StructureType.Array);

        IEarlyExit[] exits = GetExits(keys, false, cfg);

        Assert.Empty(exits);
    }

    [Fact]
    public void GetExits_IgnoreCaseAscii_DoesNotRejectCaseVariants()
    {
        string[] keys = ["Alpha", "bravo", "CHARLIE"];
        EarlyExitConfig cfg = EarlyExitConfig.Default with { MaxCandidates = 50, MinRejectionRatio = 0f, MinItemCount = 0 };

        IEarlyExit[] exits = GetExits(keys, true, cfg);

        Assert.DoesNotContain(exits, static x => x is UnitAtLessThanEarlyExit or UnitAtGreaterThanEarlyExit);

        foreach (IEarlyExit exit in exits)
        {
            Func<string, bool> func = EarlyExitTestEvaluator.Create<string>(exit);
            Assert.False(func("Alpha"));
            Assert.False(func("BRAVO"));
            Assert.False(func("charlie"));
        }
    }

    [Fact]
    public void GetExits_IgnoreCaseNonAscii_SkipsUnitExits()
    {
        string[] keys = ["ÆpreOne", "ÆpreTwo", "ÆpreSix"];
        EarlyExitConfig cfg = EarlyExitConfig.Default with { MaxCandidates = 50, MinRejectionRatio = 0f, MinItemCount = 0 };

        IEarlyExit[] exits = GetExits(keys, true, cfg);

        Assert.Contains(exits, static x => x is LengthGreaterThanEarlyExit);
        Assert.DoesNotContain(exits, static x => x is UnitAtNotEqualEarlyExit or UnitAtLessThanEarlyExit or UnitAtGreaterThanEarlyExit or UnitAtBitmapEarlyExit);
    }

    [Fact]
    public void GetExits_SparseLengths_EmitsLengthBitmapAndRange()
    {
        string[] keys = ["a", "abcdefghij"];
        EarlyExitConfig cfg = EarlyExitConfig.Default with { MaxCandidates = 50, MinRejectionRatio = 0f, MinItemCount = 0 };

        IEarlyExit[] exits = GetExits(keys, false, cfg);

        Assert.Contains(exits, static x => x is LengthLessThanEarlyExit { Value: 1 });
        Assert.Contains(exits, static x => x is LengthGreaterThanEarlyExit { Value: 10 });
        Assert.Contains(exits, static x => x is LengthInRangeEarlyExit { Min: 1, Max: 10 });

        LengthBitmapEarlyExit bitmap = exits.OfType<LengthBitmapEarlyExit>().First();
        Assert.Equal(513UL, bitmap.BitSet);
    }

    [Theory]
    [InlineData(62, 70, 65)]
    [InlineData(65, 193, 66)]
    public void GetExits_LongSparseLengths_EmitsBitmapRejectingMissingResidues(int minLength, int maxLength, int missingLength)
    {
        string[] keys = [new string('a', minLength), new string('b', maxLength)];
        EarlyExitConfig cfg = EarlyExitConfig.Default with { MaxCandidates = 50, MinRejectionRatio = 0f, MinItemCount = 0 };

        LengthBitmapEarlyExit bitmap = Assert.Single(GetExits(keys, false, cfg).OfType<LengthBitmapEarlyExit>());
        Func<string, bool> reject = EarlyExitTestEvaluator.Create<string>(bitmap);

        Assert.All(keys, key => Assert.False(reject(key)));
        Assert.True(reject(new string('c', missingLength)));
        Assert.False(reject(new string('c', maxLength + 64)));
    }

    [Fact]
    public void GetExits_Length64_MapsToBit63()
    {
        string[] keys = ["a", new string('b', 64)];
        EarlyExitConfig cfg = EarlyExitConfig.Default with { MaxCandidates = 50, MinRejectionRatio = 0f, MinItemCount = 0 };

        IEarlyExit[] exits = GetExits(keys, false, cfg);

        LengthBitmapEarlyExit bitmap = exits.OfType<LengthBitmapEarlyExit>().Single();
        Assert.Equal((1UL << 0) | (1UL << 63), bitmap.BitSet);
    }

    [Fact]
    public void GetExits_DenseLengths_DoesNotEmitLengthBitmap()
    {
        string[] keys = ["a", "bb", "ccc", "dddd"];
        EarlyExitConfig cfg = EarlyExitConfig.Default with { MaxCandidates = 50, MinRejectionRatio = 0f, MinItemCount = 0 };

        IEarlyExit[] exits = GetExits(keys, false, cfg);

        Assert.DoesNotContain(exits, static x => x is LengthBitmapEarlyExit);
    }

    [Fact]
    public void GetExits_SparseAndDenseUnits_EmitsUnitAtBitmapOnlyForSparse()
    {
        EarlyExitConfig cfg = EarlyExitConfig.Default with { MaxCandidates = 50, MinRejectionRatio = 0f, MinItemCount = 0 };

        IEarlyExit[] sparse = GetExits(["alpha", "zulu"], false, cfg);
        Assert.Contains(sparse, static x => x is UnitAtBitmapEarlyExit { Offset: >= 0 });

        IEarlyExit[] dense = GetExits(["apple", "banana"], false, cfg);
        Assert.DoesNotContain(dense, static x => x is UnitAtBitmapEarlyExit { Offset: >= 0 });
    }

    [Fact]
    public void GetExits_MinimumLengthGuardBelowThreshold_KeepsGuardBeforeUnitExits()
    {
        string[] keys = ["a", new string('x', 98), new string('y', 99), new string('z', 100)];
        EarlyExitConfig cfg = EarlyExitConfig.Default with { MaxCandidates = 3 };

        IEarlyExit[] exits = GetExits(keys, false, cfg);

        int guardIndex = Array.FindIndex(exits, static x => x is LengthLessThanEarlyExit { Value: 1 });
        int unitIndex = Array.FindIndex(exits, static x => x is UnitAtLessThanEarlyExit or UnitAtGreaterThanEarlyExit or UnitAtNotEqualEarlyExit or UnitAtBitmapEarlyExit);
        Assert.True(unitIndex >= 0);
        Assert.True(guardIndex >= 0);
        Assert.True(guardIndex < unitIndex);
    }

    [Fact]
    public void GetExits_MinimumLengthGuardNotTopCandidate_KeepsGuardBeforeUnitExits()
    {
        string[] keys = ["a", new string('x', 98) + "m", new string('y', 99) + "o", new string('z', 100) + "q"];
        EarlyExitConfig cfg = EarlyExitConfig.Default with { MaxCandidates = 3 };

        IEarlyExit[] exits = GetExits(keys, false, cfg);

        int guardIndex = Array.FindIndex(exits, static x => x is LengthLessThanEarlyExit { Value: 1 });
        int unitIndex = Array.FindIndex(exits, static x => x is UnitAtInRangeEarlyExit or UnitAtLessThanEarlyExit or UnitAtGreaterThanEarlyExit or UnitAtNotEqualEarlyExit or UnitAtBitmapEarlyExit);
        Assert.True(unitIndex >= 0);
        Assert.True(guardIndex >= 0);
        Assert.True(guardIndex < unitIndex);
    }

    [Fact]
    public void GetExits_IgnoreCaseWithCharGaps_DoesNotEmitUnitAtInRange()
    {
        string[] keys = ["Apple_m", "Banana_n", "Date_p", "Egg_q"];
        EarlyExitConfig cfg = EarlyExitConfig.Default with { MaxCandidates = 50, MinRejectionRatio = 0f, MinItemCount = 0 };

        IEarlyExit[] exits = GetExits(keys, true, cfg);

        Assert.DoesNotContain(exits, static x => x is UnitAtInRangeEarlyExit);
    }

    [Fact]
    public void GetExits_FirstAndLastCharGaps_EmitsUnitAtInRange()
    {
        // First chars: a, b, d, e (gap at 'c'). Last chars: m, n, p, q (gap at 'o').
        string[] keys = ["apple_m", "banana_n", "date_p", "egg_q"];
        EarlyExitConfig cfg = EarlyExitConfig.Default with { MaxCandidates = 50, MinRejectionRatio = 0f, MinItemCount = 0 };

        IEarlyExit[] exits = GetExits(keys, false, cfg);

        Assert.Contains(exits, static x => x is UnitAtInRangeEarlyExit { Min: 'b', Max: 'd', Offset: 0 });
        Assert.Contains(exits, static x => x is UnitAtInRangeEarlyExit { Min: 'n', Max: 'p', Offset: -1 });
    }

    [Fact]
    public void Evaluate_IsAsciiOnlyEarlyExit_RejectsOnlyNonAsciiInput()
    {
        IsAsciiOnlyEarlyExit exit = new IsAsciiOnlyEarlyExit();
        Func<string, bool> func = EarlyExitTestEvaluator.Create<string>(exit);

        Assert.False(func("abc"));
        Assert.False(func("abc\u007f"));
        Assert.True(func("abc\u0080"));
        Assert.True(func("\u00e9"));
    }

    private static IEarlyExit[] GetExits(string[] keys, bool ignoreCase, EarlyExitConfig config)
    {
        StringKeyProperties props = KeyAnalyzer.GetStringProperties(keys, ignoreCase, GeneratorEncoding.Utf16CodeUnits, TestContext.Current.CancellationToken);
        return StringEarlyExits.GetExits(StructureType.Array, props, config, ignoreCase, (uint)keys.Length);
    }
}