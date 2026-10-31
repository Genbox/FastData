using System.ComponentModel.DataAnnotations;

namespace Genbox.FastData.Library.Analysis.Segments;

public sealed record SegmentMergeConfig : IValidatableObject
{
    private const string PositiveWeightTotalMessage = "Merge similarity weights must have a finite positive total.";

    /// <summary>The minimum weighted similarity score, from 0 to 1, required to merge adjacent segments.</summary>
    [Range(0.0d, 1.0d)]
    public double MergeThreshold { get; init; } = 0.75d;

    /// <summary>Gets whether a one-segment region is greedily absorbed between mergeable neighbors.</summary>
    public bool AbsorbIsolatedSegments { get; init; } = true;

    /// <summary>Weight given to how well both segments individually fit their shared model.</summary>
    [Range(0.0d, 1.0d)]
    public double RecognitionScoreSimilarityWeight { get; init; } = 0.30d;

    /// <summary>Weight given to the difference between the segments' undamped model fit scores.</summary>
    [Range(0.0d, 1.0d)]
    public double FitSimilarityWeight { get; init; } = 0.15d;

    /// <summary>Weight given to the similarity of the segments' mean value gaps.</summary>
    [Range(0.0d, 1.0d)]
    public double GapSimilarityWeight { get; init; } = 0.15d;

    /// <summary>Weight given to the similarity of the segments' value densities.</summary>
    [Range(0.0d, 1.0d)]
    public double DensitySimilarityWeight { get; init; } = 0.10d;

    /// <summary>Weight given to the segments' gap, bucket, and delta-bit entropy similarity.</summary>
    [Range(0.0d, 1.0d)]
    public double EntropySimilarityWeight { get; init; } = 0.15d;

    /// <summary>Weight given to continuity across the boundary between the segments.</summary>
    [Range(0.0d, 1.0d)]
    public double BoundarySimilarityWeight { get; init; } = 0.15d;

    internal double SimilarityWeightTotal => RecognitionScoreSimilarityWeight + FitSimilarityWeight + GapSimilarityWeight + DensitySimilarityWeight + EntropySimilarityWeight + BoundarySimilarityWeight;

    private bool HasPositiveWeightTotal => double.IsFinite(SimilarityWeightTotal) && SimilarityWeightTotal > 0.0d;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!HasPositiveWeightTotal)
            yield return new ValidationResult(PositiveWeightTotalMessage);
    }
}