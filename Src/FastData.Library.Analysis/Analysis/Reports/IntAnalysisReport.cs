using Genbox.FastData.Library.Analysis.Analysis.Classification;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Modeling;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Reports;

public sealed class IntAnalysisReport<T>
{
    internal IntAnalysisReport(ulong range, IntValueStats<T> values, IntRangeStats ranges, IntGapStats gaps, IntDistributionStats distribution, IntBitStats bits, ModelFitSet models, IntStructureClassification structure, LinearRankModel rankPrediction, CurveResidualStats linearResiduals, CurveResidualStats exponentialResiduals, CurveResidualStats powerLawResiduals)
    {
        Range = range;
        Values = values;
        Ranges = ranges;
        Gaps = gaps;
        Distribution = distribution;
        Bits = bits;
        Models = models;
        Structure = structure;
        RankPrediction = rankPrediction;
        LinearResiduals = linearResiduals;
        ExponentialResiduals = exponentialResiduals;
        PowerLawResiduals = powerLawResiduals;
    }

    public ulong Range { get; }
    public IntValueStats<T> Values { get; }
    public IntRangeStats Ranges { get; }
    public IntGapStats Gaps { get; }
    public IntDistributionStats Distribution { get; }
    public IntBitStats Bits { get; }
    public ModelFitSet Models { get; }
    public IntStructureClassification Structure { get; }
    public LinearRankModel RankPrediction { get; }
    public CurveResidualStats LinearResiduals { get; }
    public CurveResidualStats ExponentialResiduals { get; }
    public CurveResidualStats PowerLawResiduals { get; }

    /// <summary>Gets payload size estimates for explicit alternative membership layouts, independent of the selected model.</summary>
    public IntStorageEstimates Storage
    {
        get
        {
            ulong keyBytes = (ulong)(Bits.BitWidth / 8);
            ulong rawBytes = (ulong)Values.Count * keyBytes;
            ulong bitmapBytes = keyBytes + (Range / 8UL) + 1UL;
            ulong rangeBytes = 2UL * (ulong)Ranges.Count * keyBytes;
            ulong offsetBits = (ulong)Values.Count * (ulong)RequiredOffsetBitWidth;
            ulong packedBytes = keyBytes + ((offsetBits + 7UL) / 8UL);
            return new IntStorageEstimates(rawBytes, bitmapBytes, rangeBytes, packedBytes);
        }
    }

    public double Density => IntStructureClassifier.CalculateDensity(Values.Count, Range);
    public double MultiValueRangeRatio => IntStructureClassifier.CalculateMultiValueRangeRatio(Values.Count, Ranges);
    public double NormalizedDeltaBitEntropy => Bits.BitWidth == 0 ? 0.0d : Gaps.DeltaBitEntropy / Bits.BitWidth;
    public int RequiredOffsetBitWidth => CalculateRequiredBitWidth(Range);
    public int RequiredIndexBitWidth => Values.Count <= 1 ? 0 : CalculateRequiredBitWidth((ulong)(Values.Count - 1));

    public double GetValueBitEntropy(int bitIndex) => MathHelper.CalculateBinaryEntropy(Bits.SetBitCounts.Span[bitIndex], Values.Count);
    public double GetDeltaBitEntropy(int bitIndex) => MathHelper.CalculateBinaryEntropy(Gaps.DeltaBitCounts.Span[bitIndex], Gaps.Count);

    private static int CalculateRequiredBitWidth(ulong value) => 64 - (int)ulong.LeadingZeroCount(value);
}