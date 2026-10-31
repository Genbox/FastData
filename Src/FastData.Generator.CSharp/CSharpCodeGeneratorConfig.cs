using Genbox.FastData.Enums;
using JetBrains.Annotations;

namespace Genbox.FastData.Generator.CSharp;

/// <summary>Configures C# source generation through the portable IR.</summary>
[PublicAPI]
public sealed record CSharpCodeGeneratorConfig : CodeGeneratorConfig
{
    /// <summary>Creates a C# generator configuration.</summary>
    public CSharpCodeGeneratorConfig(string className) : base(className, GeneratorEncoding.Utf16CodeUnits) {}

    /// <summary>The namespace for the generated type, or null for the global namespace.</summary>
    public string? Namespace { get; init; }

    /// <summary>Gets the generated type visibility.</summary>
    public ClassVisibility ClassVisibility { get; init; } = ClassVisibility.Internal;

    /// <summary>Gets the generated API shape.</summary>
    public ClassType ClassType { get; init; } = ClassType.Static;

    /// <summary>Gets the conditional rendering policy.</summary>
    public BranchType ConditionalBranchType { get; init; } = BranchType.Switch;
}