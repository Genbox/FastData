using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Modeling.Evidence;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling;

internal static class IntModelScorer
{
    private const double ExponentialFullGrowthSlope = 0.50d;
    private const double PowerLawFullExponentDistance = 0.35d;
    private const double PeriodicFullDistinctivenessGap = 0.25d;
    private const double DenseFullRunLength = 16.0d;
    private const double BitFullAlignment = 4.0d;
    private const double UniformBucketEntropyWeight = 0.45d;
    private const double UniformGapEntropyWeight = 0.40d;
    private const double UniformLowBitEntropyWeight = 0.15d;
    private const double UniformStructurePenaltyWeight = 0.35d;

    public static IntModelScores Score(in IntCurveEvidence curves, in IntCurveResiduals residuals, in IntGapStats gaps, in IntRangeStats ranges, IntDistributionStats distribution, in IntBitStats bits)
    {
        int observationCount = curves.ObservationCount;
        ModelFit linear = CalculateLinearFit(curves.LinearRegression, residuals.Linear, in gaps);
        ModelFit piecewiseLinear = CalculatePiecewiseLinearFit(in gaps, observationCount);
        CurveFit exponential = CurveFit.SelectBest(new CurveFit(CalculateExponentialFit(curves.OffsetExponentialRegression, residuals.OffsetExponential, in gaps, curves.OffsetExponentialSlope), residuals.OffsetExponential), new CurveFit(CalculateExponentialFit(curves.RawExponentialRegression, residuals.RawExponential, in gaps, curves.RawExponentialSlope), residuals.RawExponential));
        CurveFit powerLaw = CurveFit.SelectBest(new CurveFit(CalculatePowerLawFit(curves.OffsetPowerLawRegression, residuals.OffsetPowerLaw, in gaps), residuals.OffsetPowerLaw), new CurveFit(CalculatePowerLawFit(curves.RawPowerLawRegression, residuals.RawPowerLaw, in gaps), residuals.RawPowerLaw), new CurveFit(CalculateNormalizedPowerLawFit(in curves, residuals.NormalizedPowerLaw, in gaps), residuals.NormalizedPowerLaw));
        ModelFit bitPattern = CalculateBitPatternFit(in bits, observationCount);
        ModelFit denseRanges = CalculateDenseRangesFit(in ranges, observationCount);
        ModelFit periodicGaps = CalculatePeriodicGapsFit(in gaps, observationCount);

        double structureRecognition = ModelFitHelper.MaxRecognitionScore(linear, piecewiseLinear, exponential.Fit, powerLaw.Fit, bitPattern, denseRanges, periodicGaps);
        ModelFit uniformRandom = CalculateUniformRandomFit(in gaps, distribution, in bits, structureRecognition, observationCount);

        ModelFitSet models = new ModelFitSet(linear, piecewiseLinear, exponential.Fit, powerLaw.Fit, uniformRandom, bitPattern, denseRanges, periodicGaps);
        return new IntModelScores(models, exponential.Residuals, powerLaw.Residuals);
    }

    private static ModelFit CalculateLinearFit(IntRegressionEvidence regression, CurveResidualStats residuals, in IntGapStats gaps)
    {
        if (regression.Count < 3)
            return ModelFitHelper.NoFit(ModelType.Linear);

        double score = regression.RSquared * CurveFitHelper.LinearQuality(residuals, gaps.CoefficientOfVariation);
        return ModelFitHelper.Create(ModelType.Linear, score, regression.Count);
    }

    private static ModelFit CalculatePiecewiseLinearFit(in IntGapStats gaps, int totalCount)
    {
        if (gaps.Count < 2 || gaps.RepeatedGapRunCount < 2)
            return ModelFitHelper.NoFit(ModelType.PiecewiseLinear);

        double coverage = MathHelper.Clamp01(gaps.RepeatedGapCount / (double)gaps.Count);
        return ModelFitHelper.Create(ModelType.PiecewiseLinear, coverage, totalCount);
    }

    private static ModelFit CalculateExponentialFit(IntRegressionEvidence regression, CurveResidualStats residuals, in IntGapStats gaps, double slope)
    {
        if (regression.Count < 3)
            return ModelFitHelper.NoFit(ModelType.Exponential);

        double growthScore = gaps.Last == gaps.Max ? MathHelper.Clamp01(Math.Abs(slope) / ExponentialFullGrowthSlope) : 0.0d;
        return ModelFitHelper.Create(ModelType.Exponential, regression.RSquared * CurveFitHelper.ResidualQuality(residuals) * growthScore, regression.Count);
    }

    private static ModelFit CalculatePowerLawFit(IntRegressionEvidence regression, CurveResidualStats residuals, in IntGapStats gaps)
    {
        if (regression.Count < 4)
            return ModelFitHelper.NoFit(ModelType.PowerLaw);

        double exponent = regression.Slope;
        double exponentScore = MathHelper.Clamp01(Math.Abs(exponent - 1.0d) / PowerLawFullExponentDistance);
        bool gapShapeMatches = PowerLawGapShapeMatches(exponent, in gaps);
        double score = gapShapeMatches ? regression.RSquared * CurveFitHelper.ResidualQuality(residuals) * exponentScore : 0.0d;
        return ModelFitHelper.Create(ModelType.PowerLaw, score, regression.Count);
    }

    private static ModelFit CalculateNormalizedPowerLawFit(in IntCurveEvidence curves, CurveResidualStats residuals, in IntGapStats gaps)
    {
        if (residuals.SampleCount < 4)
            return ModelFitHelper.NoFit(ModelType.PowerLaw);

        double exponent = curves.NormalizedPowerExponent;
        bool gapShapeMatches = PowerLawGapShapeMatches(exponent, in gaps);
        double strength = MathHelper.Clamp01(Math.Abs(exponent - 1.0d) / PowerLawFullExponentDistance);
        double score = gapShapeMatches ? CurveFitHelper.ResidualQuality(residuals) * strength : 0.0d;
        return ModelFitHelper.Create(ModelType.PowerLaw, score, curves.ObservationCount);
    }

    internal static bool PowerLawGapShapeMatches(double exponent, in IntGapStats gaps) => exponent >= 1.0d ? gaps.Last == gaps.Max : gaps.First == gaps.Max;

    private static ModelFit CalculatePeriodicGapsFit(in IntGapStats gaps, int totalCount)
    {
        if (totalCount < 16 || gaps.DominantCycleLength < 2)
            return ModelFitHelper.NoFit(ModelType.PeriodicGaps);

        double distinctiveness = MathHelper.Clamp01((1.0d - gaps.AdjacentMatchRatio) / PeriodicFullDistinctivenessGap);
        double score = MathHelper.Clamp01(gaps.CycleMatchRatio) * distinctiveness;
        return ModelFitHelper.Create(ModelType.PeriodicGaps, score, totalCount);
    }

    private static ModelFit CalculateDenseRangesFit(in IntRangeStats ranges, int totalCount)
    {
        if (totalCount < 3 || ranges.Count == 0)
            return ModelFitHelper.NoFit(ModelType.DenseRanges);

        double coverage = MathHelper.Clamp01(ranges.ValuesInMultiValueRanges / (double)totalCount);
        double runLengthScore = MathHelper.Clamp01(ranges.Mean / DenseFullRunLength);
        double score = coverage * (0.5d + (0.5d * runLengthScore));
        return ModelFitHelper.Create(ModelType.DenseRanges, score, totalCount);
    }

    private static ModelFit CalculateBitPatternFit(in IntBitStats bits, int totalCount)
    {
        if (totalCount < 3 || bits.UsedBitMask == 0)
            return ModelFitHelper.NoFit(ModelType.BitPattern);

        double alignmentScore = MathHelper.Clamp01(bits.TrailingZeroAlignment / BitFullAlignment);
        double lowBitScore = 1.0d - bits.NormalizedLowBitsEntropy;
        double structureScore = Math.Max(bits.ConstantBitRatio, Math.Max(alignmentScore, lowBitScore));
        return ModelFitHelper.Create(ModelType.BitPattern, structureScore, totalCount);
    }

    private static ModelFit CalculateUniformRandomFit(in IntGapStats gaps, IntDistributionStats distribution, in IntBitStats bits, double structureRecognition, int totalCount)
    {
        if (totalCount < 4 || !DistributionHelper.SupportsUniformity(totalCount, distribution.MaximumQuantileDeviation, distribution.OccupancyDispersion))
            return ModelFitHelper.NoFit(ModelType.UniformRandom);

        double entropyScore = (distribution.NormalizedEntropy * UniformBucketEntropyWeight) + (gaps.NormalizedEntropy * UniformGapEntropyWeight) + (bits.NormalizedLowBitsEntropy * UniformLowBitEntropyWeight);
        double randomness = Math.Min(entropyScore, gaps.NormalizedEntropy);
        double structureDiscount = 1.0d - (structureRecognition * UniformStructurePenaltyWeight);
        double score = MathHelper.Clamp01(randomness * structureDiscount);
        return ModelFitHelper.Create(ModelType.UniformRandom, score, totalCount);
    }
}