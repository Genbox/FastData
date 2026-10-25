using System.Globalization;
using System.Text;
using Genbox.FastData.Analyzer.Analysis.Stats;

namespace Genbox.FastData.Analyzer.Analysis.Accumulators;

/// <summary>Counts Unicode scalars in disjoint character categories.</summary>
/// <remarks>
/// Scalars are classified by <see cref="Rune.IsWhiteSpace" /> and then <see cref="UnicodeCategory" />. All-ASCII text uses a precomputed
/// 128-entry category table instead of per-scalar Unicode lookups.
/// </remarks>
internal sealed class StringCharacterStatsAccumulator
{
    private const int Letter = 0;
    private const int Digit = 1;
    private const int WhiteSpace = 2;
    private const int Punctuation = 3;
    private const int Symbol = 4;
    private const int Control = 5;
    private const int Other = 6;
    private const int CategoryCount = 7;

    // Built with the same rules as Update(Rune), so both paths classify ASCII identically.
    private static readonly byte[] AsciiCategories = CreateAsciiCategories();

    private readonly long[] _counts = new long[CategoryCount];
    private long _asciiCount;

    public void Update(Rune rune)
    {
        if (rune.IsAscii)
            _asciiCount++;

        _counts[Classify(rune)]++;
    }

    /// <summary>Counts every character of text that is entirely ASCII.</summary>
    public void UpdateAscii(ReadOnlySpan<char> asciiText)
    {
        byte[] categories = AsciiCategories;
        long[] counts = _counts;

        foreach (char c in asciiText)
            counts[categories[c]]++;

        _asciiCount += asciiText.Length;
    }

    public StringCharacterStats Snapshot() => new StringCharacterStats(
        _asciiCount,
        _counts[Letter],
        _counts[Digit],
        _counts[WhiteSpace],
        _counts[Punctuation],
        _counts[Symbol],
        _counts[Control],
        _counts[Other]);

    // Classify each scalar into one disjoint bucket, giving Unicode whitespace precedence.
    private static int Classify(Rune rune)
    {
        if (Rune.IsWhiteSpace(rune))
            return WhiteSpace;

        return Rune.GetUnicodeCategory(rune) switch
        {
            UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter => Letter,
            UnicodeCategory.DecimalDigitNumber => Digit,
            UnicodeCategory.ConnectorPunctuation or UnicodeCategory.DashPunctuation or UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation or UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OtherPunctuation => Punctuation,
            UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.OtherSymbol => Symbol,
            UnicodeCategory.Control => Control,
            _ => Other
        };
    }

    private static byte[] CreateAsciiCategories()
    {
        byte[] categories = new byte[128];

        for (int c = 0; c < categories.Length; c++)
            categories[c] = (byte)Classify(new Rune(c));

        return categories;
    }
}