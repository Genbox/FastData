namespace Genbox.FastData.Library.Analysis.Analysis.Helpers;

internal static class DistributionHelper
{
    // Conservative, sample-size-aware shape evidence shared with the structural classifier. This is not a p-value:
    // coordinates are conditioned on the observed endpoints and integer domains can be discrete.
    public static bool SupportsUniformity(int count, double maximumQuantileDeviation, double occupancyDispersion) => maximumQuantileDeviation <= UniformQuantileDeviationLimit(count) && occupancyDispersion <= 2.0d;

    /// <summary>Returns 1.63/√n, the asymptotic Kolmogorov-Smirnov critical value at roughly the 1% level, as a maximum quantile deviation.</summary>
    public static double UniformQuantileDeviationLimit(int count) => 1.63d / Math.Sqrt(count);
}