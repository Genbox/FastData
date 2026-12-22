using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Internal.Analysis.Data;

namespace Genbox.FastData.Internal;

internal static class StringStructures
{
    internal static StructureType GetBest(ReadOnlyMemory<string> keys, bool hasValues, LengthData lengths, bool allowApproximate, StructureConfig config, Func<ReadOnlyMemory<string>, HashData> getHashData)
    {
        uint keyCount = (uint)keys.Length;

        if (config.IsEnabled(StructureType.SingleValue) && keyCount == 1)
            return StructureType.SingleValue;

        if (config.IsEnabled(StructureType.BloomFilter) && allowApproximate && !hasValues)
            return StructureType.BloomFilter;

        float density = lengths.DistinctLengthCount / ((lengths.LengthRanges.Max - lengths.LengthRanges.Min) + 1f);

        if (config.IsEnabled(StructureType.KeyLength) && lengths.UniqueLengths && config.CheckDensityLimits(StructureType.KeyLength, density))
            return StructureType.KeyLength;

        if (config.IsEnabled(StructureType.KeyLengthBuckets) && lengths.DistinctLengthCount > 1 && lengths.MaxKeysPerLength <= 5 && config.CheckItemCountLimits(StructureType.KeyLengthBuckets, keyCount) && config.CheckDensityLimits(StructureType.KeyLengthBuckets, density))
            return StructureType.KeyLengthBuckets;

        if (config.IsEnabled(StructureType.Conditional) && config.CheckItemCountLimits(StructureType.Conditional, keyCount))
            return StructureType.Conditional;

        if (config.IsEnabled(StructureType.HashTablePerfect) && getHashData(keys).HashCodesPerfect)
            return StructureType.HashTablePerfect;

        if (config.IsEnabled(StructureType.Hyble))
            return StructureType.Hyble;

        if (config.IsEnabled(StructureType.HashTable))
            return StructureType.HashTable;

        if (config.IsEnabled(StructureType.BinarySearch))
            return StructureType.BinarySearch;

        if (config.IsEnabled(StructureType.Array))
            return StructureType.Array;

        throw new InvalidOperationException("No enabled string structure matched the requested configuration.");
    }
}