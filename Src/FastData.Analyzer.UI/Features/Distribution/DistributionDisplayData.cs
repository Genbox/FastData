using Genbox.FastData.Analyzer.UI.Presentation.Statistics;

namespace Genbox.FastData.Analyzer.UI.Features.Distribution;

internal sealed record DistributionDisplayData(
    IReadOnlyList<ValueDistributionBucketViewModel> Buckets,
    IReadOnlyList<SummaryStatViewModel> Stats,
    DistributionBucketCountSelection BucketCountSelection,
    string Title = "Value distribution",
    string Subtitle = "Equal-range histogram with cumulative distribution overlay.");