using Genbox.FastData.Generator.CSharp.Enums;
using Genbox.FastData.Generator.Enums;
using JetBrains.Annotations;

namespace Genbox.FastData.Generator.CSharp;

/// <summary>Configures C# source generation.</summary>
[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public sealed record CSharpCodeGeneratorConfig(string className)
{
    /// <summary>Gets or sets the generated record or struct name.</summary>
    public string ClassName { get; init; } = className;

    /// <summary>Gets or sets the namespace for the generated type.</summary>
    public string? Namespace { get; init; }

    /// <summary>Gets or sets the generated type visibility.</summary>
    public ClassVisibility ClassVisibility { get; init; } = ClassVisibility.Internal;

    /// <summary>Gets or sets the generated type shape.</summary>
    public ClassType ClassType { get; init; } = ClassType.Static;

    /// <summary>Gets or sets C#-specific generator options.</summary>
    public CSharpOptions GeneratorOptions { get; init; }

    /// <summary>Gets or sets how conditional structures are emitted.</summary>
    public BranchType ConditionalBranchType { get; init; } = BranchType.Switch;
}