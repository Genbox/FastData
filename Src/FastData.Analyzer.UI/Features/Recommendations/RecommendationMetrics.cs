namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

internal readonly record struct RecommendationMetrics(bool IsApproximate, bool HasCompleteMemory, long GeneratedBytes, double? NanosecondsPerQuery);