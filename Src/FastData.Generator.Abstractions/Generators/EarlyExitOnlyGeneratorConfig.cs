using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.EarlyExits;

namespace Genbox.FastData.Generators;

/// <summary>Generator configuration for early-exit-only benchmarks where no data structure is involved.</summary>
public sealed class EarlyExitOnlyGeneratorConfig(EarlyExitPlan earlyExits) : GeneratorConfigBase(StructureType.None, earlyExits, 0, false, StructureCapability.Membership);