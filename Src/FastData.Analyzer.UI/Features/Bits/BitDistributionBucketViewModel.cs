using Genbox.FastData.Analyzer.UI.Analysis;

namespace Genbox.FastData.Analyzer.UI.Features.Bits;

internal sealed record BitDistributionBucketViewModel(int Bit, int SetCount, int TotalValueCount, double Entropy)
{
    public double Ratio => SetCount / (double)TotalValueCount;
    public string Count => SetCount.ToInvariant("N0");
    public string Percent => Ratio.ToInvariant("P1");
    public string EntropyPercent => Entropy.ToInvariant("P1");
}