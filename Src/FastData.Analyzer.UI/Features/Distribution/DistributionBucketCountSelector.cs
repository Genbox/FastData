namespace Genbox.FastData.Analyzer.UI.Features.Distribution;

internal static class DistributionBucketCountSelector
{
    internal const int MaxDistributionBucketCount = 1024;
    internal const int MaxAutomaticBucketCount = 128;

    public static DistributionBucketCountSelection Select(int? requestedBucketCount, int plottedValueCount, UInt128 domainCardinality)
    {
        if (plottedValueCount <= 0 || domainCardinality == UInt128.Zero)
            return new DistributionBucketCountSelection(requestedBucketCount, 0);

        int domainLimit = domainCardinality > UInt128.CreateChecked(int.MaxValue)
            ? int.MaxValue
            : int.CreateChecked(domainCardinality);

        int selectedBucketCount;

        if (requestedBucketCount.HasValue)
            selectedBucketCount = Math.Clamp(requestedBucketCount.Value, 1, MaxDistributionBucketCount);
        else
        {
            int riceBucketCount = int.CreateChecked(Math.Ceiling(2.0d * Math.Cbrt(plottedValueCount)));
            selectedBucketCount = Math.Min(riceBucketCount, Math.Min(MaxAutomaticBucketCount, plottedValueCount));
        }

        return new DistributionBucketCountSelection(requestedBucketCount, Math.Min(selectedBucketCount, domainLimit));
    }
}