namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

internal readonly record struct RecommendationRanking(bool IsFastest, bool IsSmallest, bool IsParetoOptimal, double SizeBar, double TimeBar, double? Efficiency);