namespace Genbox.FastData.Library.Analysis.Analysis.Enums;

/// <summary>Identifies how an entropy value was calculated.</summary>
public enum EntropyEstimationMode
{
    /// <summary>Entropy was calculated from exact value frequencies.</summary>
    Exact,

    /// <summary>Entropy was estimated from frequencies in bounded hash buckets.</summary>
    HashedBuckets
}