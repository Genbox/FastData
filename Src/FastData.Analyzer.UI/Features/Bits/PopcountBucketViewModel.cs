using Genbox.FastData.Analyzer.UI.Analysis;

namespace Genbox.FastData.Analyzer.UI.Features.Bits;

internal sealed record PopcountBucketViewModel(int Popcount, int CountValue, int TotalValueCount)
{
    public string Count => CountValue.ToInvariant("N0");
    public string Percent => (CountValue / (double)TotalValueCount).ToInvariant("P1");
}