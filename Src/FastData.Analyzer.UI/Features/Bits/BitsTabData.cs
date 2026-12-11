using Genbox.FastData.Analyzer.UI.Presentation.Statistics;

namespace Genbox.FastData.Analyzer.UI.Features.Bits;

internal sealed record BitsTabData(
    IReadOnlyList<SummaryStatGroupViewModel> StatGroups,
    IReadOnlyList<BitStatusViewModel> Status,
    IReadOnlyList<LowByteBucketViewModel> LowByteHeatmap,
    IReadOnlyList<BitDistributionBucketViewModel> Distribution,
    IReadOnlyList<BitDistributionBucketViewModel> DeltaDistribution,
    IReadOnlyList<PopcountBucketViewModel> PopcountDistribution);