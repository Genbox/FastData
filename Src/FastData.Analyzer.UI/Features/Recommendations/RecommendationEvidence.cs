using System.Numerics;
using Genbox.FastData.Library.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Reports;

namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

/// <summary>The analysis facts that recommendation rationales cite. Facts that do not apply to a key type keep their defaults.</summary>
internal sealed record RecommendationEvidence(int UniqueCount)
{
    public double Density { get; init; }
    public double MultiValueRangeCoverage { get; init; }
    public double AverageRunLength { get; init; }
    public bool HasUniformSpread { get; init; }

    public bool IsSparseInteger { get; init; }
    public bool HasDenseIntegerDomain { get; init; }
    public string? LinearModelName { get; init; }
    public bool HasLinearModel => LinearModelName != null;

    public static RecommendationEvidence FromInteger<T>(IntAnalysisReport<T> analysis) where T : struct, IBinaryInteger<T> => new RecommendationEvidence(analysis.Values.Count)
    {
        IsSparseInteger = analysis.Structure.RangeStructure == RangeStructureType.Sparse,
        HasDenseIntegerDomain = analysis.Structure.RangeStructure == RangeStructureType.DenseRanges || analysis.Density >= 0.5d,
        LinearModelName = GetLinearModelName(analysis.Models.SelectedModel.Type),
        Density = analysis.Density,
        MultiValueRangeCoverage = analysis.MultiValueRangeRatio,
        AverageRunLength = analysis.Ranges.Mean,
        HasUniformSpread = analysis.Structure.SpatialSpread == SpatialSpreadType.UniformSpread
    };

    public static RecommendationEvidence FromFloatingPoint<T>(FloatAnalysisReport<T> analysis) => new RecommendationEvidence(analysis.Values.Count)
    {
        HasUniformSpread = DistributionHelper.SupportsUniformity(analysis.Values.Count, analysis.Buckets.MaximumQuantileDeviation, analysis.Buckets.OccupancyDispersion),
        LinearModelName = GetLinearModelName(analysis.Models.SelectedModel.Type)
    };

    public static RecommendationEvidence FromString(StringAnalysisReport analysis) => new RecommendationEvidence(analysis.Values.Count);

    private static string? GetLinearModelName(ModelType model) => model is ModelType.Linear or ModelType.PiecewiseLinear ? model.ToString() : null;
}