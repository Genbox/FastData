using Genbox.FastData.Analyzer.UI.Analysis;

namespace Genbox.FastData.Analyzer.UI.Tests.Analysis;

public class AnalyzerNumberFormatTests
{
    [Fact]
    public void FormatCompactRange_ShortensOnlyWhenNeededAndKeepsTheExactRange()
    {
        Assert.Equal(("1,024 - 18,128", null), AnalyzerNumberFormat.FormatCompactRange(1024.0d, "1,024", 18128.0d, "18,128"));
        Assert.Equal(("1,024 - 9.87M", "1,024 - 9,871,552"), AnalyzerNumberFormat.FormatCompactRange(1024.0d, "1,024", 9871552.0d, "9,871,552"));
    }

    [Theory]
    [InlineData(1000000.0d, "1M")]
    [InlineData(9871552.0d, "9.87M")]
    [InlineData(48213000.0d, "48.2M")]
    [InlineData(482130000.0d, "482M")]
    [InlineData(999600000.0d, "1B")]
    [InlineData(4527310.2d, "4.53M")]
    [InlineData(-2500000.0d, "-2.5M")]
    [InlineData(18446744073709551615.0d, "1.84E+19")]
    public void FormatCompact_LargeValuesUseShortSuffixes(double value, string expected) => Assert.Equal(expected, AnalyzerNumberFormat.FormatCompact(value));

    [Theory]
    [InlineData(0.0d)]
    [InlineData(18128.0d)]
    [InlineData(999999.0d)]
    public void FormatCompact_SmallOrInvalidValuesAreShownInFull(double value) => Assert.Null(AnalyzerNumberFormat.FormatCompact(value));
}