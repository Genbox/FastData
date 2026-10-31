using Genbox.FastData.Library.Analysis.Analysis;
using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Reports;

namespace Genbox.FastData.Library.Analysis.Tests;

public class IntStructureAnalysisTests
{
    private const int ValueCount = 256;

    [Fact]
    public void Analyze_ReportsOverlappingStructureClassifications()
    {
        ulong[] values = new ulong[ValueCount];

        for (int i = 0; i < values.Length; i++)
            values[i] = (ulong)i * 16UL;

        IntAnalysisReport<ulong> analysis = Analyze(values);

        Assert.Equal(SpatialSpreadType.UniformSpread, analysis.Structure.SpatialSpread);
        Assert.Equal(GapPatternType.Constant, analysis.Structure.GapPattern);
        Assert.Equal(RangeStructureType.Sparse, analysis.Structure.RangeStructure);
        Assert.True(analysis.Structure.BitStructure.HasFlag(BitStructureType.Alignment));
        Assert.True(analysis.Structure.BitStructure.HasFlag(BitStructureType.FixedBits));
        Assert.True(analysis.Structure.BitStructure.HasFlag(BitStructureType.LowBitPattern));
        Assert.Equal(4, analysis.Bits.TrailingZeroAlignment);
        Assert.Equal(1.0d / 3.0d, analysis.Bits.ConstantBitRatio, 12);
        Assert.Equal(0.50d, analysis.Bits.NormalizedLowBitsEntropy, 12);
    }

    [Fact]
    public void Analyze_RecognizesExactPeriodicGapsAndRetainsPeriod()
    {
        ReadOnlySpan<ulong> cycle = [3UL, 11UL, 5UL, 17UL];
        ulong[] values = new ulong[ValueCount];

        for (int i = 1; i < values.Length; i++)
            values[i] = values[i - 1] + cycle[(i - 1) % cycle.Length];

        IntAnalysisReport<ulong> analysis = Analyze(values);

        Assert.Equal(GapPatternType.Periodic, analysis.Structure.GapPattern);
        Assert.Equal(cycle.Length, analysis.Gaps.DominantCycleLength);
        Assert.Equal(1.0d, analysis.Gaps.CycleMatchRatio, 12);
        Assert.True(analysis.Gaps.CoefficientOfVariation > 0.0d);
    }

    [Fact]
    public void Analyze_RecognizesClusteredDenseRanges()
    {
        const int ClusterSize = 32;
        const ulong ClusterSpacing = 1024UL;
        ulong[] values = new ulong[ValueCount];

        for (int i = 0; i < values.Length; i++)
            values[i] = ((ulong)(i / ClusterSize) * ClusterSpacing) + (ulong)(i % ClusterSize);

        IntAnalysisReport<ulong> analysis = Analyze(values);

        Assert.Equal(SpatialSpreadType.Clustered, analysis.Structure.SpatialSpread);
        Assert.Equal(GapPatternType.PiecewiseConstant, analysis.Structure.GapPattern);
        Assert.Equal(RangeStructureType.DenseRanges, analysis.Structure.RangeStructure);
        Assert.True(analysis.MultiValueRangeRatio >= 0.80d);
        Assert.True(analysis.Ranges.Mean >= 8.0d);
    }

    private static IntAnalysisReport<ulong> Analyze(ulong[] values) => IntAnalyzer<ulong>.Analyze(values, TestContext.Current.CancellationToken);
}