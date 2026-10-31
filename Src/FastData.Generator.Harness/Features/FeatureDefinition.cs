using Genbox.FastData.Generator.Building;

namespace Genbox.FastData.Generator.Harness.Features;

/// <summary>Declares a feature program's functions into the builder and registers the calls that exercise them.</summary>
internal delegate void FeatureDefinition(FastDataProgramBuilder builder, FeatureCalls calls);