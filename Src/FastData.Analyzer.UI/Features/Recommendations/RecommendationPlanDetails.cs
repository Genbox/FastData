using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Generators;

namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

internal sealed record RecommendationPlanDetails
{
    internal RecommendationPlanDetails(BenchmarkPlanResult source)
    {
        Source = source;

        if (source.MemoryUsage is {} memory)
        {
            string sizeText = AnalyzerNumberFormat.FormatBytes(memory.EstimatedDataBytes);
            string completeSizeText = memory.IsEstimate ? $"Estimate, {sizeText}" : sizeText;
            bool isComplete = memory.IsComplete();
            GeneratedSizeText = isComplete ? completeSizeText : $"Partial, {sizeText}";
            string scope = isComplete
                ? "Logical lookup-data accounting; runtime headers, alignment and generated code are excluded. Target layout can differ."
                : "Partial logical lookup data; unknown components are excluded from the total. Excluded from Smallest and Pareto comparisons.";

            MemoryCaveat = string.IsNullOrWhiteSpace(memory.Note) ? scope : $"{scope} {memory.Note}";
            MemoryComponents = FormatMemoryComponents(memory);
        }
        else
        {
            GeneratedSizeText = "Unavailable";
            MemoryCaveat = "No logical memory report is available for this candidate.";
            MemoryComponents = [];
        }

        EarlyExits = source.EarlyExits.Select(static exit => new RecommendationEarlyExitViewModel(AnalyzerNumberFormat.StripGenericArity(exit.Name), exit.OperationCount)).ToArray();
    }

    internal BenchmarkPlanResult Source { get; }
    public string GeneratedSizeText { get; }
    public string MemoryCaveat { get; }
    public IReadOnlyList<RecommendationMemoryComponentViewModel> MemoryComponents { get; }
    public IReadOnlyList<RecommendationEarlyExitViewModel> EarlyExits { get; }
    public bool HasEarlyExits => EarlyExits.Count > 0;
    private HashFunctionMetadata? Hash => Source.Hash;
    public bool HasHashFunction => Hash != null;
    public string HashName => Hash?.Name ?? "None";
    public string HashInstructionCountText => Hash?.HashInstructionCount.ToInvariant("N0") ?? string.Empty;

    private static RecommendationMemoryComponentViewModel[] FormatMemoryComponents(GenerationMemoryInfo memory) => memory.Components.Select(static component =>
        new RecommendationMemoryComponentViewModel(component.Name, component.Bytes.HasValue ? AnalyzerNumberFormat.FormatBytes(component.Bytes.Value) : "Unknown",
            component.IsEstimate ? "Estimate." : "Reported bytes.")).ToArray();
}