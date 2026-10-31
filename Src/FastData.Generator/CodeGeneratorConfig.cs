using Genbox.FastData.Enums;
using JetBrains.Annotations;

namespace Genbox.FastData.Generator;

/// <summary>Configures the generated type and text encoding for an IR backend.</summary>
[PublicAPI]
public record CodeGeneratorConfig
{
    /// <summary>Creates a generator configuration.</summary>
    public CodeGeneratorConfig(string className, GeneratorEncoding encoding = GeneratorEncoding.Utf8Bytes)
    {
        ClassName = className;
        Encoding = encoding;
    }

    /// <summary>The generated type name.</summary>
    public string ClassName { get; init; }

    /// <summary>The string encoding model used by the generated lookup.</summary>
    public GeneratorEncoding Encoding { get; init; }
}