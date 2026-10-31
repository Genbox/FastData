using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Expressions;
using Genbox.FastData.Generators.StringHash.Framework;
using JetBrains.Annotations;

namespace Genbox.FastData.Generators;

/// <summary>Provides configuration data for numeric code generators in the FastData library.</summary>
[PublicAPI]
public sealed class NumericGeneratorConfig : GeneratorConfigBase
{
    internal NumericGeneratorConfig(StructureType structureType, uint itemCount, object minValue, object maxValue, AnnotatedExpr[] earlyExits, bool typeReductionEnabled, bool hasZero, StructureCapability requiredCapabilities, NumericHashInfo? hashInfo, string hashName, int hashInstructionCount) : base(structureType, earlyExits, itemCount, typeReductionEnabled, requiredCapabilities)
    {
        Constants = new NumericConstants(minValue, maxValue);
        HasZero = hasZero;
        HashInfo = hashInfo;
        HashName = hashName;
        HashInstructionCount = hashInstructionCount;
    }

    /// <summary>Gets the display name of the numeric hash implementation.</summary>
    public string HashName { get; }

    internal int HashInstructionCount { get; }

    /// <summary>Gets the selected hash over normalized key bits, or null for the default numeric hash.</summary>
    public NumericHashInfo? HashInfo { get; }

    /// <summary>Gets numeric metadata constants emitted with the generated structure.</summary>
    public NumericConstants Constants { get; }

    /// <summary>Gets a value indicating whether the input data contains zero.</summary>
    public bool HasZero { get; }
}