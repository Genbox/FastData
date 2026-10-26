using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Extensions;

namespace Genbox.FastData.Internal;

internal static class NumericStructures<TKey>
{
    internal static StructureType GetBest(ReadOnlyMemory<TKey> keys, bool hasValues, float density, bool allowApproximate, int rangeCount, ulong range, float denseIntegralValueMaxRangeFactor, StructureConfig config, Func<ReadOnlyMemory<TKey>, HashData> getHashData)
    {
        uint keyCount = (uint)keys.Length;

        TypeCode typeCode = Type.GetTypeCode(typeof(TKey));

        if (config.IsEnabled(StructureType.SingleValue) && keyCount == 1)
            return StructureType.SingleValue;

        // Floating-point min/max ranges are not exact for sparse keys: [1.0, 3.0] would also accept 2.0.
        // Keep RangeStructure to integral keys where ranges represent discrete consecutive values.
        if (config.IsEnabled(StructureType.Range) && typeCode.IsIntegral() && !hasValues && IsRangeCompressionAccepted(keyCount, rangeCount) &&
            config.CheckItemCountLimits(StructureType.Range, (uint)rangeCount))
            return StructureType.Range;

        if (config.IsEnabled(StructureType.BloomFilter) && allowApproximate && !hasValues)
            return StructureType.BloomFilter;

        if (hasValues && config.IsEnabled(StructureType.BitSet) && typeCode.IsIntegral() && config.CheckValueLimits(StructureType.BitSet, range) &&
            IsDenseIntegralValueRangeAccepted(keyCount, range, denseIntegralValueMaxRangeFactor))
            return StructureType.BitSet;

        if (!hasValues && config.IsEnabled(StructureType.BitSet) && typeCode.IsIntegral() && config.CheckValueLimits(StructureType.BitSet, range) && config.CheckDensityLimits(StructureType.BitSet, density))
            return StructureType.BitSet;

        if (config.IsEnabled(StructureType.Conditional) && config.CheckItemCountLimits(StructureType.Conditional, keyCount))
            return StructureType.Conditional;

        if (config.IsEnabled(StructureType.RrrBitVector) && typeCode.IsIntegral() && !hasValues && config.CheckItemCountLimits(StructureType.RrrBitVector, keyCount) &&
            config.CheckDensityLimits(StructureType.RrrBitVector, density) && config.CheckValueLimits(StructureType.RrrBitVector, range))
            return StructureType.RrrBitVector;

        if (config.IsEnabled(StructureType.EliasFano) && typeCode.IsIntegral() && !hasValues && config.CheckItemCountLimits(StructureType.EliasFano, keyCount) && config.CheckDensityLimits(StructureType.EliasFano, density))
            return StructureType.EliasFano;

        HashData hashData = getHashData(keys);

        if (config.IsEnabled(StructureType.HashTablePerfect) && hashData.HashCodesPerfect)
            return StructureType.HashTablePerfect;

        if (config.IsEnabled(StructureType.Hyble))
            return StructureType.Hyble;

        if (config.IsEnabled(StructureType.HashTable))
            return StructureType.HashTable;

        if (config.IsEnabled(StructureType.BinarySearch))
            return StructureType.BinarySearch;

        if (config.IsEnabled(StructureType.Array))
            return StructureType.Array;

        throw new InvalidOperationException("No enabled numeric structure matched the requested configuration.");

        static bool IsDenseIntegralValueRangeAccepted(uint keyCount, ulong range, float maxRangeFactor)
        {
            if (float.IsNaN(maxRangeFactor) || float.IsInfinity(maxRangeFactor) || maxRangeFactor < 1f)
                return false;

            double slots = range + 1.0;
            return slots <= keyCount * (double)maxRangeFactor;
        }

        // A single range is emitted as two constants. Multiple ranges use two endpoints each.
        static bool IsRangeCompressionAccepted(uint keyCount, int rangeCount) => rangeCount == 1 || (uint)rangeCount * 2UL < keyCount;
    }
}