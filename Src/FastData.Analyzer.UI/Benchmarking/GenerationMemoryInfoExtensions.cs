namespace Genbox.FastData.Analyzer.UI.Benchmarking;

internal static class GenerationMemoryInfoExtensions
{
    /// <summary>Gets whether every component has a reported byte count. Estimates can be complete.</summary>
    internal static bool IsComplete(this GenerationMemoryInfo memory) => memory.Components.All(static component => component.Bytes.HasValue);
}