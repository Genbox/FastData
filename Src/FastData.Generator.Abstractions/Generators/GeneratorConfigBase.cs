using System.Diagnostics.CodeAnalysis;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.EarlyExits;

namespace Genbox.FastData.Generators;

/// <summary>Provides configuration data for code generators in the FastData library.</summary>
public abstract class GeneratorConfigBase(StructureType structureType, EarlyExitPlan earlyExits, uint itemCount, bool typeReductionEnabled, StructureCapability requiredCapabilities)
{
    /// <summary>Gets the structure being generated.</summary>
    public StructureType StructureType { get; } = structureType;

    /// <summary>Gets metadata for the lookup hash, or null when the structure does not use one.</summary>
    [SuppressMessage("Major Code Smell", "S3060:\"is\" should not be used with \"this\"", Justification = "The two configuration kinds are a closed set, and the metadata combines values that each kind stores differently.")]
    public HashFunctionMetadata? HashFunction
    {
        get
        {
            if (StructureType is not (StructureType.BloomFilter or StructureType.HashTable or StructureType.HashTableCompact or StructureType.HashTablePerfect or StructureType.Hyble or StructureType.ConstMap))
                return null;

            return this switch
            {
                StringGeneratorConfig { HashInfo: {} hash } strings => new HashFunctionMetadata(hash.Name, hash.HashInstructionCount, true, strings.Encoding == GeneratorEncoding.Utf16CodeUnits ? sizeof(char) : 1),
                NumericGeneratorConfig numeric => new HashFunctionMetadata(numeric.HashName, numeric.HashInstructionCount, false, 1),
                _ => null
            };
        }
    }

    /// <summary>Gets the set of early exit strategies used by the generator to optimize code generation.</summary>
    public EarlyExitPlan EarlyExits { get; } = earlyExits;

    /// <summary>Gets the number of keys in the dataset.</summary>
    public uint ItemCount { get; } = itemCount;

    /// <summary>Gets a value indicating whether data structures use the smallest possible fixed-width types for internal storage.</summary>
    public bool TypeReductionEnabled => typeReductionEnabled;

    /// <summary>Gets the generated data-structure capabilities required by the caller.</summary>
    public StructureCapability RequiredCapabilities { get; } = requiredCapabilities;

    /// <summary>Gets whether a source value may be null. Padding in a structure is excluded.</summary>
    public bool ValuesMayBeNull { get; init; } = true;

    /// <summary>Gets the metadata about the generator, such as version and creation time.</summary>
    public Metadata Metadata { get; } = new Metadata(typeof(GeneratorConfigBase).Assembly.GetName().Version!, DateTimeOffset.UtcNow);
}