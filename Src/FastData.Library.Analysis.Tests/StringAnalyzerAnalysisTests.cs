using Genbox.FastData.Library.Analysis.Analysis;
using Genbox.FastData.Library.Analysis.Analysis.Reports;

namespace Genbox.FastData.Library.Analysis.Tests;

public class StringAnalyzerAnalysisTests
{
    [Fact]
    public void Analyze_ComputesValueLengthCharacterAndAffixStatsForMixedUnicodeValues()
    {
        string[] values = ["", "A", "é", "漢", "😀"];
        StringAnalysisReport report = Analyze(values);

        Assert.Equal("", report.Values.Min);
        Assert.Equal("😀", report.Values.Max);
        Assert.Equal(5, report.Values.Count);
        Assert.Equal(0L, report.Utf16CodeUnits.Min);
        Assert.Equal(2L, report.Utf16CodeUnits.Max);
        Assert.Equal(5L, report.Utf16CodeUnits.Total);
        Assert.Equal(5, report.Utf16CodeUnits.Count);
        Assert.Equal(0L, report.Utf8Bytes.Min);
        Assert.Equal(4L, report.Utf8Bytes.Max);
        Assert.Equal(10L, report.Utf8Bytes.Total);
        Assert.Equal(5, report.Utf8Bytes.Count);
        Assert.Equal(0L, report.UnicodeScalars.Min);
        Assert.Equal(1L, report.UnicodeScalars.Max);
        Assert.Equal(4L, report.UnicodeScalars.Total);
        Assert.Equal(5, report.UnicodeScalars.Count);
        Assert.Equal(4, report.Characters.TotalCount);
        Assert.Equal(1, report.Characters.AsciiCount);
        Assert.Equal(3, report.Characters.LetterCount);
        Assert.Equal(0, report.Characters.DigitCount);
        Assert.Equal(0, report.Characters.WhiteSpaceCount);
        Assert.Equal(0, report.Characters.PunctuationCount);
        Assert.Equal(1, report.Characters.SymbolCount);
        Assert.Equal(0, report.Characters.ControlCount);
        Assert.Equal(0, report.Characters.OtherCount);
        Assert.Equal(0, report.CommonPrefixUtf16CodeUnits);
        Assert.Equal(0, report.CommonSuffixUtf16CodeUnits);
    }

    [Fact]
    public void Analyze_ClassifiesUnicodeCategoriesWithWhitespacePrecedence()
    {
        string[] values = ["\u0001", " \t", "A1!", "\u0301", "😀"];
        StringAnalysisReport report = Analyze(values);

        Assert.Equal(8, report.Characters.TotalCount);
        Assert.Equal(6, report.Characters.AsciiCount);
        Assert.Equal(1, report.Characters.LetterCount);
        Assert.Equal(1, report.Characters.DigitCount);
        Assert.Equal(2, report.Characters.WhiteSpaceCount);
        Assert.Equal(1, report.Characters.PunctuationCount);
        Assert.Equal(1, report.Characters.SymbolCount);
        Assert.Equal(1, report.Characters.ControlCount);
        Assert.Equal(1, report.Characters.OtherCount);
        Assert.Equal(0.25d, report.Characters.WhiteSpaceRatio, 12);
    }

    [Theory]
    [InlineData(new[] { "pre-one-end", "pre-two-end", "pre-zed-end" }, 4, 4)]
    [InlineData(new[] { "aa-end", "ab-no", "ac-end" }, 1, 0)]
    [InlineData(new[] { "😀x", "😁y" }, 0, 0)]
    [InlineData(new[] { "\U00010000", "\U00010400" }, 0, 0)]
    [InlineData(new[] { "😀a", "😀b" }, 2, 0)]
    [InlineData(new[] { "a😀", "b😀", "c😀" }, 0, 2)]
    public void Analyze_ComputesCommonAffixesWithoutSplittingSurrogatePairs(string[] values, int expectedPrefixLength, int expectedSuffixLength)
    {
        StringAnalysisReport report = Analyze(values);

        Assert.Equal(expectedPrefixLength, report.CommonPrefixUtf16CodeUnits);
        Assert.Equal(expectedSuffixLength, report.CommonSuffixUtf16CodeUnits);
    }

    private static StringAnalysisReport Analyze(string[] values) => StringAnalyzer.Analyze(values, TestContext.Current.CancellationToken);
}