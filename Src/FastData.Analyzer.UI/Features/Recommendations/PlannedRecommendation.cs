using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Enums;

namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

internal sealed record PlannedRecommendation(
    BenchmarkPlanResult Plan,
    StructureType StructureType,
    RecommendationTier Tier,
    string Reason,
    bool IsDefault,
    string FitReason = "");