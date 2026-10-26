using Genbox.FastData.Enums;
using Genbox.FastData.Internal.Analysis.Properties;

namespace Genbox.FastData.Internal;

internal sealed class StringAnalysis : KeyAnalysis<string>
{
    internal StringKeyProperties? Properties { get; set; }
    internal Dictionary<StructureType, StringHashAnalysis> Hashes { get; } = new Dictionary<StructureType, StringHashAnalysis>();

    internal void AddHash(StructureType structure, StringHashAnalysis hash)
    {
        if (structure is StructureType.BloomFilter or StructureType.ConstMap)
            Hashes.Add(structure, hash);
        else
        {
            Hashes.Add(StructureType.HashTable, hash);
            Hashes.Add(StructureType.HashTableCompact, hash);
            Hashes.Add(StructureType.HashTablePerfect, hash);
            Hashes.Add(StructureType.Hyble, hash);
        }
    }
}