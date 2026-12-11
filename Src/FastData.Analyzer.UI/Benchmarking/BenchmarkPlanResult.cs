using Genbox.FastData.Enums;
using Genbox.FastData.Generators;

namespace Genbox.FastData.Analyzer.UI.Benchmarking;

/// <summary>Core-owned facts for a candidate, or the core's reason it cannot generate it.</summary>
internal sealed record BenchmarkPlanResult(StructureType RequestedStructureId, StructureType? ActualStructureId, GenerationMemoryInfo? MemoryUsage, EarlyExitInfo[] EarlyExits, HashFunctionMetadata? Hash = null, string? InapplicableReason = null, bool IsProvisional = false, bool IsApproximate = false)
{
    public bool IsApplicable => ActualStructureId != null;

    internal static BenchmarkPlanResult Create(StructureType requested, GenerationInfo info, bool isProvisional) =>
        new BenchmarkPlanResult(requested, info.Structure, info.MemoryUsage, info.EarlyExits.ToArray(), info.HashFunction, IsProvisional: isProvisional, IsApproximate: info.IsApproximate);

    internal static BenchmarkPlanResult Inapplicable(StructureType requested, string reason) =>
        new BenchmarkPlanResult(requested, null, null, [], InapplicableReason: reason);
}