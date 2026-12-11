namespace Genbox.FastData.Analyzer.UI.Presentation.Statistics;

internal sealed record SummaryStatGroupViewModel(string Name, IReadOnlyList<SummaryStatViewModel> Stats, bool IsPrimary = false);