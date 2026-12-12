using Genbox.FastData.Analyzer.UI.Analysis;

namespace Genbox.FastData.Analyzer.UI.Benchmarking;

internal static class BenchmarkLimits
{
    // Logical data size and source size grow differently. Even a small byte table can produce millions of literals.
    private const int MaximumDataBytes = 32 * 1024 * 1024;
    private const int MaximumTableElements = 1_000_000;

    public const int DefaultQueryCount = 4_096;
    public const int MaximumGeneratedQueryByteCount = 32 * 1024 * 1024;

    internal static void CheckGeneration(GenerationInfo info)
    {
        long bytes = info.MemoryUsage.EstimatedDataBytes;
        if (bytes > MaximumDataBytes)
            throw new InvalidOperationException($"Estimated table data exceeds the Analyzer limit of {MaximumDataBytes.ToInvariant("N0")} bytes ({bytes.ToInvariant("N0")} bytes required).");

        // "items" describes the input, including keys compressed into a single range.
        long elements = info.Dimensions.Sum(static dimension => dimension.Key == "items" ? 0 : dimension.Value);
        if (elements > MaximumTableElements)
            throw new InvalidOperationException($"The tables need {elements.ToInvariant("N0")} elements. The Analyzer limit is {MaximumTableElements.ToInvariant("N0")}.");
    }
}