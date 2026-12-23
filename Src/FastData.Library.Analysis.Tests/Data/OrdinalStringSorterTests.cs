using System.Text;
using Genbox.FastData.Library.Analysis.Data;

namespace Genbox.FastData.Library.Analysis.Tests.Data;

public class OrdinalStringSorterTests
{
    [Fact]
    public void TrySort_StringsWithSharedPrefixes_MatchesOrdinalArraySort()
    {
        Random random = new Random(42);
        string[] alphabet = ["a", "b", "ab", "\0", "é", "￿", "耀", "\U0001F600"];
        string[] values = new string[OrdinalStringSorter.MinimumLength + 1000];

        for (int i = 0; i < values.Length; i++)
        {
            // Shared prefixes longer than the packed prefix force the full-comparison tie-break; short and empty strings test padding.
            StringBuilder builder = new StringBuilder(i % 3 == 0 ? "prefix-shared-" : string.Empty);
            int length = random.Next(0, 8);

            for (int j = 0; j < length; j++)
                builder.Append(alphabet[random.Next(alphabet.Length)]);

            values[i] = builder.ToString();
        }

        string[] expected = (string[])values.Clone();
        Array.Sort(expected, StringComparer.Ordinal);

        Assert.True(OrdinalStringSorter.TrySort(values, StringComparer.Ordinal));
        Assert.Equal(expected, values);
    }
}