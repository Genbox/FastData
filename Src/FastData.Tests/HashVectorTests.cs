using System.Globalization;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Tests;

// The expected values come from upstream, or from an independent model for the hashes FastData defines itself. See Vectors/README.md.
public class HashVectorTests
{
    private static string Text(ulong value) => value.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void AvalancheNumericHash_SplitMix64Vectors_MatchesFinalizer()
    {
        Func<ulong, ulong> program = AvalancheNumericHash.Info.Program.CompileNumeric();

        foreach (string[] line in VectorFile.Read("Structures.txt", "mix64"))
        {
            ulong value = ulong.Parse(line[1], CultureInfo.InvariantCulture);
            Assert.Equal(line[2], Text(AvalancheNumericHash.Hash(value)));
            Assert.Equal(line[2], Text(program(value)));
        }
    }

    [Fact]
    public void GetProgram_Djb2Vectors_MatchesModel()
    {
        foreach (string[] line in VectorFile.Read("Structures.txt", "djb2"))
        {
            GeneratorEncoding encoding = string.Equals(line[1], "utf8", StringComparison.Ordinal) ? GeneratorEncoding.Utf8Bytes : GeneratorEncoding.Utf16CodeUnits;
            byte[] input = VectorFile.FromHex(line[2]);
            IStringHash[] hashes = [DefaultStringHash.GetInstance(encoding), new Djb2StringHash(encoding, false), DefaultStringHash.GetInstance(encoding, true), new Djb2StringHash(encoding, true)];
            Assert.Equal(line[3..], hashes.Select(x => Text(x.GetProgram().Compile()(input, input.Length))));
        }
    }

    [Theory]
    [InlineData("xxh64")]
    [InlineData("whole")]
    public void GetProgram_LengthVectors_MatchesPlainAndFoldedHash(string kind)
    {
        StringHashFunc plain = GetHash(false).GetProgram().Compile();
        StringHashFunc folded = GetHash(true).GetProgram().Compile();

        // The buffer of xxHash's tests/sanity_test.c
        byte[] buffer = new byte[4096];
        ulong generator = 2654435761;

        for (int i = 0; i < buffer.Length; i++)
        {
            buffer[i] = (byte)(generator >> 56);
            generator = unchecked(generator * 11400714785074694797);
        }

        foreach (string[] line in VectorFile.Read("Structures.txt", kind))
        {
            int length = int.Parse(line[1], CultureInfo.InvariantCulture);
            Assert.Equal(string.Join(' ', line[2..]), string.Create(CultureInfo.InvariantCulture, $"{plain(buffer[..length], length)} {folded(buffer[..length], length)}"));
        }

        IStringHash GetHash(bool ignoreCase) => string.Equals(kind, "whole", StringComparison.Ordinal) ? new WholeInputStringHash(ignoreCase) : XxHash64StringHash.GetInstance(GeneratorEncoding.Utf8Bytes, ignoreCase);
    }

    [Fact]
    public void ProjectionAvalanche_MurmurHash3Vectors_MatchesFinalizer()
    {
        ProjectionStringHash hash = new ProjectionStringHash([new ProjectionRead(Alignment.Left, 0, 8)], false, ProjectionCombine.XorRotate, 0, ProjectionFinalizer.Avalanche, 0, false, 1);
        StringHashFunc program = hash.GetProgram().Compile();

        foreach (string[] line in VectorFile.Read("Structures.txt", "fmix64"))
        {
            ulong value = ulong.Parse(line[1], CultureInfo.InvariantCulture);
            Assert.Equal(line[2], Text(ProjectionStringHash.Finish(ProjectionFinalizer.Avalanche, 0, value)));
            Assert.Equal(line[2], Text(program(BitConverter.GetBytes(value), 8)));
        }
    }
}