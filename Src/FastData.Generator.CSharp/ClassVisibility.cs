#if SourceGen
namespace Genbox.FastData.SourceGenerator.Attributes;
#else
namespace Genbox.FastData.Generator.CSharp;
#endif

// This file is also compiled into FastData.SourceGenerator.Attributes, which defines SourceGen.

/// <summary>Specifies the visibility of the generated C# type.</summary>
public enum ClassVisibility : byte
{
    /// <summary>No visibility was specified.</summary>
    Unknown = 0,

    /// <summary>Generate an internal type.</summary>
    Internal,

    /// <summary>Generate a public type.</summary>
    Public
}