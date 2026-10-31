namespace Genbox.FastData.Library.Analysis.Analysis;

internal static class AnalysisConstants
{
    internal const int DefaultDistributionBucketCount = 64;
    internal const int FloatGapBucketCount = 64;
    internal const int LowBitBuckets = 256;
    internal const double NumericalTolerance = 1e-12d;

    // Longest repeating gap cycle the periodic-gaps model can detect. Must be a power of two; it sizes the
    // ring buffer of recent gaps and bounds the per-gap comparison cost.
    internal const int MaxGapCyclePeriod = 16;
}