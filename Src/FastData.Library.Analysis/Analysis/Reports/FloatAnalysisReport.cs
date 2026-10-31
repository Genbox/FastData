using Genbox.FastData.Library.Analysis.Analysis.Modeling;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Reports;

public sealed class FloatAnalysisReport<T>
{
    internal FloatAnalysisReport(FloatValueStats<T> values, FloatGapStats gaps, FloatBucketStats buckets, ModelFitSet models, LinearRankModel rankPrediction, CurveResidualStats exponentialResiduals, CurveResidualStats powerLawResiduals, CurveResidualStats linearResiduals)
    {
        Values = values;
        Gaps = gaps;
        Buckets = buckets;
        Models = models;
        RankPrediction = rankPrediction;
        ExponentialResiduals = exponentialResiduals;
        PowerLawResiduals = powerLawResiduals;
        LinearResiduals = linearResiduals;
    }

    public FloatValueStats<T> Values { get; }
    public FloatGapStats Gaps { get; }
    public FloatBucketStats Buckets { get; }
    public ModelFitSet Models { get; }
    public LinearRankModel RankPrediction { get; }
    public CurveResidualStats ExponentialResiduals { get; }
    public CurveResidualStats PowerLawResiduals { get; }
    public CurveResidualStats LinearResiduals { get; }
}