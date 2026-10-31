using System.Text;
using Genbox.FastData.Library.Analysis.Analysis.Accumulators;

namespace Genbox.FastData.Library.Analysis.Tests.Accumulators;

public class StringCharacterStatsAccumulatorTests
{
    [Fact]
    public void UpdateAscii_MatchesPerScalarClassificationForEveryAsciiCharacter()
    {
        string ascii = new string(Enumerable.Range(0, 128).Select(c => (char)c).ToArray());
        StringCharacterStatsAccumulator perScalar = new StringCharacterStatsAccumulator();
        StringCharacterStatsAccumulator bulk = new StringCharacterStatsAccumulator();

        foreach (char c in ascii)
            perScalar.Update(new Rune(c));

        bulk.UpdateAscii(ascii);

        Assert.Equal(perScalar.Snapshot(), bulk.Snapshot());
        Assert.Equal(128, bulk.Snapshot().AsciiCount);
    }
}