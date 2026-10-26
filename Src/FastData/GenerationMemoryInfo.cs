namespace Genbox.FastData;

/// <summary>Logical generated-data storage before target-specific layout and type reduction. Excludes the analysis cache.</summary>
public sealed record GenerationMemoryInfo(long EstimatedDataBytes, bool IsEstimate, string? Note, IReadOnlyList<GenerationMemoryComponent> Components);