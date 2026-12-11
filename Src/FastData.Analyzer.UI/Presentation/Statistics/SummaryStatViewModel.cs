namespace Genbox.FastData.Analyzer.UI.Presentation.Statistics;

internal sealed record SummaryStatViewModel(string Name, string Value, string? HelpText = null, string? ValueToolTip = null, string? Detail = null)
{
    public bool HasHelpText => !string.IsNullOrWhiteSpace(HelpText);
    public string EffectiveValueToolTip => ValueToolTip ?? Value;
}