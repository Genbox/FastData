using Genbox.FastData.Analyzer.UI.Benchmarking;

namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

internal sealed record RecommendationWorkloadOption(string Name, string Description)
{
    internal BenchmarkWorkloadKind Kind { get; init; }

    public override string ToString() => Name;
}