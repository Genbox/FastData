using Genbox.FastData.Config;
using Genbox.FastData.Generators.Abstracts;

namespace Genbox.FastData.Internal;

// Logical storage before target-language type reduction. Key slots are accounted for in GenerationInfo.
internal sealed class StructureInfo(StructureCapability capabilities)
{
    internal StructureCapability Capabilities { get; } = capabilities;
    internal List<string> Errors { get; init; } = [];
    internal bool IsSuccess => Errors.Count == 0;
    internal IEarlyExit[] MandatoryExits { get; init; } = [];
    internal (string Name, long Value)[] Dimensions { get; init; } = [];
    internal long KeySlots { get; init; }
    internal long OverheadBytes { get; init; }
    internal bool IsEstimate { get; init; }
    internal string? Note { get; init; }
}