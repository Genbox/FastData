using Genbox.FastData.Analyzer.UI.Analysis;

namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

internal sealed record RecommendationEarlyExitViewModel(string Name, int InstructionCount)
{
    public string InstructionsText => InstructionCount.ToInvariant("N0");
}