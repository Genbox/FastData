using Genbox.FastData.Analyzer.Analysis.Classification;
using Genbox.FastData.Analyzer.Analysis.Enums;
using Genbox.FastData.Analyzer.Analysis.Stats;

namespace Genbox.FastData.Analyzer.Tests.Classification;

public class IntStructureClassifierTests
{
    [Fact]
    public void ClassifySpatialSpread_PreservesInclusiveThresholds()
    {
        const int ValueCount = 100;
        double uniformLimit = 1.63d / Math.Sqrt(ValueCount);
        double clusteredLimit = uniformLimit * 1.5d;

        Assert.Equal(SpatialSpreadType.UniformSpread, Classify(valueCount: ValueCount, distribution: CreateDistribution(uniformLimit, 2.0d)).SpatialSpread);
        Assert.Equal(SpatialSpreadType.Mixed, Classify(valueCount: ValueCount, distribution: CreateDistribution(Math.BitIncrement(uniformLimit), 2.0d)).SpatialSpread);
        Assert.Equal(SpatialSpreadType.Mixed, Classify(valueCount: ValueCount, distribution: CreateDistribution(clusteredLimit, 2.0d)).SpatialSpread);
        Assert.Equal(SpatialSpreadType.Clustered, Classify(valueCount: ValueCount, distribution: CreateDistribution(Math.BitIncrement(clusteredLimit), 2.0d)).SpatialSpread);
    }

    [Fact]
    public void ClassifyGapPattern_PreservesPatternThresholds()
    {
        Assert.Equal(GapPatternType.Constant, Classify(gaps: CreateGaps(7UL, 7UL)).GapPattern);
        Assert.Equal(GapPatternType.PiecewiseConstant, Classify(gaps: CreateGaps(1UL, 2UL, repeatedGapRunCount: 2, repeatedGapCount: 8)).GapPattern);
        Assert.Equal(GapPatternType.Periodic, Classify(gaps: CreateGaps(1UL, 2UL, dominantCycleLength: 2, cycleMatchRatio: 0.85d, adjacentMatchRatio: 0.75d)).GapPattern);
        Assert.Equal(GapPatternType.Irregular, Classify(gaps: CreateGaps(1UL, 2UL, dominantCycleLength: 2, cycleMatchRatio: Math.BitDecrement(0.85d), adjacentMatchRatio: 0.75d)).GapPattern);
    }

    [Fact]
    public void ClassifyRangeStructure_PreservesDensityAndCoverageThresholds()
    {
        Assert.Equal(RangeStructureType.DenseRanges, Classify(valueCount: 10, ranges: CreateRanges(8.0d, 8)).RangeStructure);
        Assert.Equal(RangeStructureType.Sparse, Classify(valueCount: 3, range: 19UL, ranges: CreateRanges(1.0d, 0)).RangeStructure);
        Assert.Equal(RangeStructureType.Mixed, Classify(valueCount: 3, range: 18UL, ranges: CreateRanges(1.0d, 0)).RangeStructure);
        Assert.Equal(RangeStructureType.Mixed, Classify(valueCount: 10, range: 99UL, ranges: CreateRanges(1.0d, 2)).RangeStructure);
    }

    [Fact]
    public void ClassifyBitStructure_PreservesIndependentThresholds()
    {
        IntStructureClassification atThresholds = Classify(bits: CreateBits(10, 0x3fcUL, 0.50d));
        IntStructureClassification belowThresholds = Classify(bits: CreateBits(6, 0x3eUL, Math.BitIncrement(0.50d)));
        IntStructureClassification noBits = Classify(bits: CreateBits(0, 0UL, 0.0d));

        Assert.Equal(BitStructureType.Alignment | BitStructureType.FixedBits | BitStructureType.LowBitPattern, atThresholds.BitStructure);
        Assert.Equal(BitStructureType.Alignment, Classify(bits: CreateBits(12, 0xffcUL, 1.0d)).BitStructure);
        Assert.Equal(BitStructureType.FixedBits, Classify(bits: CreateBits(10, 0x3f3UL, 1.0d)).BitStructure);
        Assert.Equal(BitStructureType.LowBitPattern, Classify(bits: CreateBits(10, 0x3ffUL, 0.50d)).BitStructure);
        Assert.Equal(BitStructureType.None, belowThresholds.BitStructure);
        Assert.Equal(BitStructureType.None, noBits.BitStructure);
    }

    private static IntStructureClassification Classify(int valueCount = 10, ulong range = 99UL, IntGapStats? gaps = null, IntRangeStats? ranges = null, IntDistributionStats? distribution = null, IntBitStats? bits = null)
    {
        IntGapStats actualGaps = gaps ?? CreateGaps(1UL, 2UL);
        IntRangeStats actualRanges = ranges ?? CreateRanges(1.0d, 0);
        IntDistributionStats actualDistribution = distribution ?? CreateDistribution(0.0d, 0.0d);
        IntBitStats actualBits = bits ?? CreateBits(8, 0xffUL, 1.0d);
        return IntStructureClassifier.Classify(valueCount, range, in actualGaps, in actualRanges, actualDistribution, in actualBits);
    }

    private static IntGapStats CreateGaps(ulong min, ulong max, int repeatedGapRunCount = 0, int repeatedGapCount = 0, int dominantCycleLength = 0, double cycleMatchRatio = 0.0d, double adjacentMatchRatio = 0.0d) => new IntGapStats(min, max, min, max, min, 0.0d, 10, new EntropyStats(0.0d, 0.0d, EntropyEstimationMode.Exact), 0.0d, ReadOnlyMemory<int>.Empty, repeatedGapRunCount, repeatedGapCount, dominantCycleLength, cycleMatchRatio, adjacentMatchRatio);
    private static IntRangeStats CreateRanges(double mean, int valuesInMultiValueRanges) => new IntRangeStats(1, 10, mean, 0.0d, 10, 0.0d, valuesInMultiValueRanges);
    private static IntDistributionStats CreateDistribution(double maximumQuantileDeviation, double occupancyDispersion) => new IntDistributionStats(0.0d, 0.0d, maximumQuantileDeviation, occupancyDispersion);
    private static IntBitStats CreateBits(int bitWidth, ulong usedBitMask, double normalizedLowBitsEntropy) => new IntBitStats(bitWidth, usedBitMask, 0UL, 0.0d, normalizedLowBitsEntropy, ReadOnlyMemory<int>.Empty, ReadOnlyMemory<int>.Empty, ReadOnlyMemory<int>.Empty);
}