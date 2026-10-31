using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Modeling.Evidence;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling;

internal static class FloatModelScorer
{
    private const double FullCurveStrength = 0.35d;

    public static FloatModelFits Score(in FloatCurveEvidence evidence, in FloatCurveResiduals residuals, in FloatGapStats gaps, FloatBucketStats buckets)
    {
        // Original-space residuals measure linearity; gap variation provides local supporting evidence.
        double linearScore;
        if (evidence.ObservationCount >= 3)
            linearScore = evidence.LinearRSquared * CurveFitHelper.LinearQuality(residuals.Linear, gaps.CoefficientOfVariation);
        else
            linearScore = 0.0d;

        ModelFit linear = ModelFitHelper.Create(ModelType.Linear, linearScore, evidence.ObservationCount);
        ModelFit exponential = CalculateExponentialFit(in evidence, residuals.Exponential);
        ModelFit powerLaw = CalculatePowerLawFit(in evidence, residuals.PowerLaw);

        // Broad progression evidence can discount randomness even when the stricter linear recognizer rejects it.
        // Keep this separate from the measured quality required to label a set Linear.
        double gapStability = MathHelper.Clamp01(1.0d - gaps.CoefficientOfVariation);
        double sampleWeight = evidence.ObservationCount / (evidence.ObservationCount + 2.0d);
        double progressionEvidence = (evidence.LinearRSquared + gapStability) * 0.5d * sampleWeight;
        double curveRecognition = ModelFitHelper.MaxRecognitionScore(linear, exponential, powerLaw);
        double strongestStructure = Math.Max(progressionEvidence, curveRecognition);

        // High value/gap entropy supports uniform randomness, discounted by detected structure.
        double randomScore;

        if (DistributionHelper.SupportsUniformity(evidence.ObservationCount, buckets.MaximumQuantileDeviation, buckets.OccupancyDispersion))
        {
            double entropy = (buckets.NormalizedEntropy * 0.70d) + (gaps.NormalizedEntropy * 0.30d);
            double structureDiscount = 1.0d - (strongestStructure * 0.35d);
            randomScore = Math.Min(entropy, gaps.NormalizedEntropy) * structureDiscount;
        }
        else
            randomScore = 0.0d;

        ModelFit uniformRandom = ModelFitHelper.Create(ModelType.UniformRandom, randomScore, evidence.ObservationCount);
        return new FloatModelFits(linear, exponential, powerLaw, uniformRandom);
    }

    private static ModelFit CalculateExponentialFit(in FloatCurveEvidence evidence, CurveResidualStats residuals)
    {
        if (evidence.ExponentialSampleCount < 3 || residuals.SampleCount == 0)
            return ModelFitHelper.NoFit(ModelType.Exponential);

        double curvature = MathHelper.Clamp01(Math.Abs(evidence.ExponentialSlope) / FullCurveStrength);
        double score = CurveFitHelper.ResidualQuality(residuals) * curvature;
        return ModelFitHelper.Create(ModelType.Exponential, score, evidence.ObservationCount);
    }

    private static ModelFit CalculatePowerLawFit(in FloatCurveEvidence evidence, CurveResidualStats residuals)
    {
        if (evidence.PowerLawSampleCount < 3 || residuals.SampleCount == 0)
            return ModelFitHelper.NoFit(ModelType.PowerLaw);

        double score = CalculatePowerLawScore(evidence.PowerLawExponent, residuals);
        return ModelFitHelper.Create(ModelType.PowerLaw, score, evidence.ObservationCount);
    }

    public static double CalculatePowerLawScore(double exponent, CurveResidualStats residuals) => CurveFitHelper.ResidualQuality(residuals) * MathHelper.Clamp01(Math.Abs(exponent - 1.0d) / FullCurveStrength);
}