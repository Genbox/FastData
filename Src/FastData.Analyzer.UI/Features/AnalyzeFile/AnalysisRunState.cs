namespace Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;

internal enum AnalysisRunState
{
    None,
    Scanning,
    Ready,
    Parsing,
    Analyzing,
    /// <summary>A sampled result is published while the full input is analyzed.</summary>
    Refining,
    Succeeded,
    Failed,
    Canceled
}