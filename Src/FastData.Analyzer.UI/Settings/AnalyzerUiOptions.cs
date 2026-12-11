using System.ComponentModel.DataAnnotations;
using Genbox.FastData.Analyzer.UI.Features.Distribution;

namespace Genbox.FastData.Analyzer.UI.Settings;

internal sealed class AnalyzerUiOptions
{
    internal const string SectionName = "UserInterface";

    [Range(1, DistributionBucketCountSelector.MaxDistributionBucketCount)]
    public int DefaultDistributionBucketCount { get; init; } = 16;

    [Range(0, int.MaxValue)]
    public int DistributionRefreshDebounceMilliseconds { get; init; } = 120;
}