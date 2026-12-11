using System.Diagnostics.CodeAnalysis;

namespace Genbox.FastData.Analyzer.UI.Features.AnalyzeFile;

[SuppressMessage("Design", "CA1515:Consider making public types internal", Justification = "The state is a parameter of public xUnit theory methods in the UI test assembly.")]
public enum AnalysisRunState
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