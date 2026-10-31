using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

/// <summary>Disjoint Unicode scalar category counts plus an independent ASCII count.</summary>
/// <param name="AsciiCount">The independent count of scalars in the ASCII range; these scalars are also included in one category count.</param>
/// <param name="LetterCount">Scalars in any Unicode letter category.</param>
/// <param name="DigitCount">Scalars in the Unicode decimal-digit category.</param>
/// <param name="WhiteSpaceCount">Scalars recognized as Unicode whitespace. This classification takes precedence over general categories such as control.</param>
/// <param name="PunctuationCount">Scalars in any Unicode punctuation category.</param>
/// <param name="SymbolCount">Scalars in any Unicode symbol category.</param>
/// <param name="ControlCount">Scalars in the Unicode control category that are not Unicode whitespace.</param>
/// <param name="OtherCount">Scalars not included in the whitespace, letter, decimal-digit, punctuation, symbol, or control categories.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct StringCharacterStats(long AsciiCount, long LetterCount, long DigitCount, long WhiteSpaceCount, long PunctuationCount, long SymbolCount, long ControlCount, long OtherCount)
{
    public long TotalCount => LetterCount + DigitCount + WhiteSpaceCount + PunctuationCount + SymbolCount + ControlCount + OtherCount;
    public double AsciiRatio => GetRatio(AsciiCount);
    public double LetterRatio => GetRatio(LetterCount);
    public double DigitRatio => GetRatio(DigitCount);
    public double WhiteSpaceRatio => GetRatio(WhiteSpaceCount);
    public double PunctuationRatio => GetRatio(PunctuationCount);
    public double SymbolRatio => GetRatio(SymbolCount);
    public double ControlRatio => GetRatio(ControlCount);
    public double OtherRatio => GetRatio(OtherCount);

    private double GetRatio(long count)
    {
        long totalCount = TotalCount;
        return totalCount == 0 ? 0.0d : count / (double)totalCount;
    }
}