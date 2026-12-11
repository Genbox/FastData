using Genbox.FastData.Analyzer.UI.Analysis;

namespace Genbox.FastData.Analyzer.UI.Features.Segments;

/// <summary>One region of the segment table. Numbers are kept raw for sorting and charts; the text properties format them for display.</summary>
internal sealed record MergedSegmentViewModel(int Index, string Segments, string Range, string Values, string Model, string ModelBackground, int SourceSegmentCount, int KeyCount, double AverageConfidenceValue, double MinimumConfidenceValue, string? ValuesToolTip = null)
{
    /// <summary>Fits below this confidence are highlighted as weak.</summary>
    public bool IsWeakFit => MinimumConfidenceValue < 0.8d;

    public string SegmentCount => SourceSegmentCount.ToInvariant("N0");
    public string ValueCount => KeyCount.ToInvariant("N0");
    public string AverageConfidence => AverageConfidenceValue.ToInvariant("P1");
    public string MinimumConfidence => MinimumConfidenceValue.ToInvariant("P1");
    public string EffectiveValuesToolTip => ValuesToolTip ?? Values;
    public string Detail => $"Region {Index}\nRaw segments: {Segments}\nUnique-key indexes: {Range}\nSource segments: {SegmentCount}";
}