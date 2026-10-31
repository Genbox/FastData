using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators;
using Genbox.FastData.Generators.Expressions;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Internal;

internal static class NumericGeneratorConfigFactory
{
    internal static NumericGeneratorConfig Create(StructureType structureType, uint itemCount, object minValue, object maxValue, AnnotatedExpr[] earlyExits, bool typeReductionEnabled, bool hasZero, StructureCapability requiredCapabilities, bool valuesMayBeNull = true)
    {
        Type type = minValue.GetType();
        NumericHashInfo? hashInfo = structureType == StructureType.BloomFilter ? AvalancheNumericHash.Info : null;
        int hashInstructionCount = hashInfo == null
            ? DefaultNumericHash.GetHashInstructionCount(type, hasZero)
            : hashInfo.HashInstructionCount + Type.GetTypeCode(type) switch
            {
                TypeCode.Single => 5,
                TypeCode.Double => 4,
                _ => 1
            };
        return new NumericGeneratorConfig(structureType, itemCount, minValue, maxValue, earlyExits, typeReductionEnabled, hasZero, requiredCapabilities, hashInfo, hashInfo?.Name ?? DefaultNumericHash.GetName(type), hashInstructionCount) { ValuesMayBeNull = valuesMayBeNull };
    }
}