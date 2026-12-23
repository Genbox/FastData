using Genbox.FastData.Library.Testing;
using static Genbox.FastData.Library.Testing.Helpers.PerfectHashHelper;

namespace Genbox.FastData.Tests;

public class PerfectHashHelperTests
{
    private readonly ulong[] _hashCodes;

    public PerfectHashHelperTests()
    {
        string[] words = ["Area", "Army", "Baby", "Back", "Ball", "Band", "Bank", "Base", "Bill", "Body"];
        _hashCodes = words.Select(x => unchecked((ulong)x.GetHashCode(StringComparison.Ordinal))).ToArray();
    }

    [Fact]
    public void Generate_MinimalTable_FindsSeed()
    {
        uint seed = Generate(_hashCodes, static (obj, seed) => Mixers.Murmur_64(obj ^ seed), 100_000);
        Assert.NotEqual(0u, seed);
    }

    [Fact]
    public void Generate_LargerTable_FindsSeed()
    {
        uint seed = Generate(_hashCodes, static (obj, seed) => Mixers.Murmur_64(obj ^ seed), 100_000, 64);
        Assert.NotEqual(0u, seed);
    }
}