using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;

namespace Genbox.FastData.Analyzer.UI.Features.Summary;

/// <param name="Glance">The headline statistics shown at a glance, in display order.</param>
internal sealed record SummaryTabData(
    IReadOnlyList<SummaryStatGroupViewModel> StatGroups,
    IReadOnlyList<SummaryCardViewModel> Cards,
    IReadOnlyList<SummaryStatViewModel> Glance,
    double? Confidence = null)
{
    internal const string DefaultChartTitle = "Value overview";
    internal const string DefaultChartSubtitle = "Sampled values across their sorted index positions.";
    public IReadOnlyList<SummaryStatGroupViewModel> PrimaryGroups { get; } = StatGroups.Where(static group => group.IsPrimary).ToArray();
    public IReadOnlyList<SummaryStatGroupViewModel> DetailedGroups { get; } = StatGroups.Where(static group => !group.IsPrimary).ToArray();
    public string ConfidenceText => Confidence?.ToInvariant("P2") ?? string.Empty;
    public double ConfidenceRatio => Confidence is {} value ? Math.Clamp(Math.Round(value * 100.0d, 2) / 100.0d, 0.0d, 1.0d) : 0.0d;
    public bool HasConfidence => Confidence.HasValue;
    public bool HasGlance => Glance.Count > 0 || HasConfidence;

    public string ChartTitle { get; init; } = DefaultChartTitle;
    public string ChartSubtitle { get; init; } = DefaultChartSubtitle;
    public string ChartValueLabel { get; init; } = "Value";
}