using Genbox.FastData.Enums;
using Genbox.FastData.Internal.Analysis.Properties;

namespace Genbox.FastData.Internal;

internal sealed class NumericAnalysis<TKey> : KeyAnalysis<TKey>
{
    internal NumericKeyProperties<TKey>? Properties { get; set; }
    internal Dictionary<StructureType, NumericHashAnalysis> Hashes { get; } = new Dictionary<StructureType, NumericHashAnalysis>();

    internal void AddHash(StructureType structure, NumericHashAnalysis hash)
    {
        if (structure == StructureType.BloomFilter)
            Hashes.Add(structure, hash);
        else
        {
            Hashes.Add(StructureType.HashTable, hash);
            Hashes.Add(StructureType.HashTableCompact, hash);
            Hashes.Add(StructureType.HashTablePerfect, hash);
            Hashes.Add(StructureType.Hyble, hash);
            Hashes.Add(StructureType.ConstMap, hash);
        }
    }
}