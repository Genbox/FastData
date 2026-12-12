using System.Numerics;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Properties;
using Genbox.FastData.Internal.Structures;

namespace Genbox.FastData.Internal;

internal sealed class NumericStructures<TKey, TValue>(ReadOnlyMemory<TKey> keys, NumericKeyProperties<TKey> props, NumericDataConfig cfg, Func<StructureType, HashData> getHashData)
    where TKey : unmanaged, INumber<TKey>, IMinMaxValue<TKey>
{
    internal Candidate GetBest(bool hasValues, StructureConfig config)
    {
        uint keyCount = (uint)keys.Length;
        int rangeCount = props.DataRanges.Ranges.Count;
        ulong range = props.Range;
        float density = props.Density;

        if (config.IsEnabled(StructureType.SingleValue) && keyCount == 1)
            return Get(StructureType.SingleValue);

        // Floating-point min/max ranges are not exact for sparse keys: [1.0, 3.0] would also accept 2.0.
        // Keep RangeStructure to integral keys where ranges represent discrete consecutive values.
        if (config.IsEnabled(StructureType.Range) && NumericType<TKey>.IsInteger && !hasValues && IsRangeCompressionAccepted(keyCount, rangeCount) &&
            config.CheckItemCountLimits(StructureType.Range, (uint)rangeCount))
            return Get(StructureType.Range);

        if (config.IsEnabled(StructureType.BloomFilter) && cfg.AllowApproximation && !hasValues)
            return Get(StructureType.BloomFilter);

        if (hasValues && config.IsEnabled(StructureType.BitSet) && NumericType<TKey>.IsInteger && config.CheckValueLimits(StructureType.BitSet, range) &&
            IsDenseIntegralValueRangeAccepted(keyCount, range, cfg.StructureSettings.DenseIntegralValueMaxRangeFactor))
            return Get(StructureType.BitSet);

        if (!hasValues && config.IsEnabled(StructureType.BitSet) && NumericType<TKey>.IsInteger && config.CheckValueLimits(StructureType.BitSet, range) && config.CheckDensityLimits(StructureType.BitSet, density))
            return Get(StructureType.BitSet);

        if (config.IsEnabled(StructureType.Conditional) && config.CheckItemCountLimits(StructureType.Conditional, keyCount))
            return Get(StructureType.Conditional);

        if (NumericType<TKey>.IsInteger && !hasValues)
        {
            if (Eligible(StructureType.RrrBitVector) && config.CheckValueLimits(StructureType.RrrBitVector, range))
                return SelectBitVector(Eligible(StructureType.EliasFano));

            if (Eligible(StructureType.EliasFano))
                return Get(StructureType.EliasFano);
        }

        if (config.IsEnabled(StructureType.HashTablePerfect) && getHashData(StructureType.HashTable).HashCodesPerfect)
            return Get(StructureType.HashTablePerfect);

        if (config.IsEnabled(StructureType.Hyble))
            return Get(StructureType.Hyble);

        if (config.IsEnabled(StructureType.HashTable))
            return Get(StructureType.HashTable);

        if (config.IsEnabled(StructureType.BinarySearch))
            return Get(StructureType.BinarySearch);

        if (config.IsEnabled(StructureType.Array))
            return Get(StructureType.Array);

        throw new InvalidOperationException("No enabled numeric structure matched the requested configuration.");

        bool Eligible(StructureType type) => config.IsEnabled(type) && config.CheckItemCountLimits(type, keyCount) && config.CheckDensityLimits(type, density);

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

    private Candidate SelectBitVector(bool eliasFanoEligible)
    {
        // Keep direct indexing. A sparse directory, RRR or masks, requires a binary search, so compare storage costs.
        Candidate rrr = Get(StructureType.RrrBitVector);
        if (!eliasFanoEligible || rrr.Structure is not RrrBitVectorStructure<TKey, TValue> { IsSparse: true })
            return rrr;

        Candidate alternative = Get(StructureType.EliasFano);
        return alternative.Info.IsSuccess && alternative.Info.OverheadBytes < rrr.Info.OverheadBytes ? alternative : rrr;
    }

    internal Candidate Get(StructureType type)
    {
        IStructure<TKey, TValue, IContext> structure = type switch
        {
            StructureType.Array => new ArrayStructure<TKey, TValue>(),
            StructureType.BinarySearch => new BinarySearchStructure<TKey, TValue>(),
            StructureType.BinarySearchInterpolation => new BinarySearchInterpolationStructure<TKey, TValue>(),
            StructureType.BitSet => new BitSetStructure<TKey, TValue>(props),
            StructureType.BloomFilter => new BloomFilterStructure<TKey, TValue>(getHashData(type)),
            StructureType.Conditional => new ConditionalStructure<TKey, TValue>(),
            StructureType.ConstMap => new ConstMapStructure<TKey, TValue>(getHashData(type)),
            StructureType.EliasFano => new EliasFanoStructure<TKey, TValue>(props.DataRanges.Min, props.DataRanges.Max, cfg.StructureSettings.EliasFanoSkipQuantum),
            StructureType.HashTable => new HashTableStructure<TKey, TValue>(getHashData(type), NumericType<TKey>.IsInteger),
            StructureType.HashTableCompact => new HashTableCompactStructure<TKey, TValue>(getHashData(type), NumericType<TKey>.IsInteger),
            StructureType.HashTablePerfect => new HashTablePerfectStructure<TKey, TValue>(getHashData(type), NumericType<TKey>.IsInteger),
            StructureType.Hyble => new HybleStructure<TKey, TValue>(getHashData(type), false),
            StructureType.Range => new RangeStructure<TKey, TValue>(props.DataRanges),
            StructureType.RrrBitVector => new RrrBitVectorStructure<TKey, TValue>(keys.Span, cfg.TypeReductionEnabled),
            StructureType.SingleValue => new SingleValueStructure<TKey, TValue>(),
            StructureType.Pgm => new PgmStructure<TKey, TValue>(cfg.StructureSettings.PgmEpsilon, cfg.StructureSettings.PgmEpsilonRecursive),
            _ => throw new InvalidOperationException($"Unsupported DataStructure {type}")
        };

        return new Candidate(type, structure, structure.GetInfo(keys));
    }

    internal readonly record struct Candidate(StructureType Type, IStructure<TKey, TValue, IContext> Structure, StructureInfo Info);
}