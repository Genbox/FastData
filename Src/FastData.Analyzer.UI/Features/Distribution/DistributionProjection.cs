using Genbox.FastData.Analyzer.UI.Presentation;

namespace Genbox.FastData.Analyzer.UI.Features.Distribution;

internal sealed record DistributionProjection(Func<DistributionDisplayOptions, DistributionDisplayData> Source, DistributionDisplayData? Display, FeatureError? Error);