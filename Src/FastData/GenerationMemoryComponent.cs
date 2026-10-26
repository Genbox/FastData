namespace Genbox.FastData;

/// <summary>A component of logical generated-data storage. Null bytes indicate an unknown size.</summary>
public sealed record GenerationMemoryComponent(string Name, long? Bytes, bool IsEstimate);