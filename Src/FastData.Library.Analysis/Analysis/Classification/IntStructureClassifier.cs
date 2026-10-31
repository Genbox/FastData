using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Classification;

internal static class IntStructureClassifier
{
    public static IntStructureClassification Classify(int valueCount, ulong range, in IntGapStats gaps, in IntRangeStats ranges, IntDistributionStats distribution, in IntBitStats bits)
    {
        SpatialSpreadType spatialSpread = ClassifySpatialSpread(valueCount, distribution);
        GapPatternType gapPattern = ClassifyGapPattern(in gaps);
        double density = CalculateDensity(valueCount, range);
        double rangeRatio = CalculateMultiValueRangeRatio(valueCount, in ranges);
        RangeStructureType rangeStructure = ClassifyRangeStructure(density, rangeRatio, in ranges);
        BitStructureType bitStructure = ClassifyBitStructure(in bits);
        return new IntStructureClassification(spatialSpread, gapPattern, rangeStructure, bitStructure);
    }

    public static double CalculateDensity(int valueCount, ulong range) => valueCount / (range + 1.0d);

    public static double CalculateMultiValueRangeRatio(int valueCount, in IntRangeStats ranges) => ranges.ValuesInMultiValueRanges / (double)valueCount;

    private static SpatialSpreadType ClassifySpatialSpread(int valueCount, IntDistributionStats distribution)
    {
        if (DistributionHelper.SupportsUniformity(valueCount, distribution.MaximumQuantileDeviation, distribution.OccupancyDispersion))
            return SpatialSpreadType.UniformSpread;

        if (distribution.MaximumQuantileDeviation > DistributionHelper.UniformQuantileDeviationLimit(valueCount) * 1.5d || distribution.OccupancyDispersion > 3.0d)
            return SpatialSpreadType.Clustered;

        return SpatialSpreadType.Mixed;
    }

    private static GapPatternType ClassifyGapPattern(in IntGapStats gaps)
    {
        if (gaps.Count <= 0)
            return GapPatternType.Unknown;

        if (gaps.IsArithmeticProgression)
            return GapPatternType.Constant;

        if (gaps.RepeatedGapRunCount >= 2 && gaps.RepeatedGapCount / (double)gaps.Count >= 0.80d)
            return GapPatternType.PiecewiseConstant;

        if (gaps.DominantCycleLength >= 2 && gaps.CycleMatchRatio >= 0.85d && gaps.AdjacentMatchRatio <= 0.75d)
            return GapPatternType.Periodic;

        return GapPatternType.Irregular;
    }

    private static RangeStructureType ClassifyRangeStructure(double density, double multiValueRangeRatio, in IntRangeStats ranges)
    {
        if (multiValueRangeRatio >= 0.80d && ranges.Mean >= 8.0d)
            return RangeStructureType.DenseRanges;

        if (density <= 0.15d && multiValueRangeRatio < 0.20d)
            return RangeStructureType.Sparse;

        return RangeStructureType.Mixed;
    }

    private static BitStructureType ClassifyBitStructure(in IntBitStats bits)
    {
        BitStructureType type = BitStructureType.None;

        if (bits.TrailingZeroAlignment >= 2)
            type |= BitStructureType.Alignment;

        if (bits.ConstantBitRatio >= 0.20d)
            type |= BitStructureType.FixedBits;

        if (bits.BitWidth > 0 && bits.NormalizedLowBitsEntropy <= 0.50d)
            type |= BitStructureType.LowBitPattern;

        return type;
    }
}