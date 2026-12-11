using Genbox.FastData.Analyzer.UI.Analysis;

namespace Genbox.FastData.Analyzer.UI.Features.Distribution;

/// <param name="Bucket">The one-based bucket number.</param>
/// <param name="Ratio">The count relative to the largest bucket.</param>
internal sealed record ValueDistributionBucketViewModel(int Bucket, string Range, int CountValue, double Share, string? ExactRange = null, string? AxisLabel = null)
{
    public string Count => CountValue.ToInvariant("N0");
    public string Percent => Share.ToInvariant("P1");
    public string EffectiveRangeToolTip => ExactRange ?? Range;
}