using System.Numerics;
using Genbox.FastData.Library.Analysis.Analysis.Normalization;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Helpers;

internal static class CurveFitHelper
{
    // These are explicit approximation tolerances in normalized value units, not calibrated probabilities.
    private const double RmsTolerance = 0.05d;
    private const double MaximumErrorTolerance = 0.10d;
    private const double DriftTolerance = 0.02d;
    private const int PowerRefinementSampleCount = 256;

    public static double ResidualQuality(CurveResidualStats residuals)
    {
        double rmsQuality = MathHelper.Clamp01(1.0d - (residuals.RootMeanSquareError / RmsTolerance));
        double peakQuality = MathHelper.Clamp01(1.0d - (residuals.MaximumAbsoluteError / MaximumErrorTolerance));
        double driftQuality = MathHelper.Clamp01(1.0d - (residuals.MaximumCumulativeResidual / DriftTolerance));
        return Math.Min(rmsQuality, Math.Min(peakQuality, driftQuality));
    }

    public static double LinearQuality(CurveResidualStats residuals, double coefficientOfVariation) => ResidualQuality(residuals) * MathHelper.Clamp01(1.0d - coefficientOfVariation);

    /// <summary>Returns the regression slope for a clean fit, otherwise the shifted-exponential slope solved in closed form from the midpoint value.</summary>
    /// <remarks>For y = (e^(s·x) - 1) / (e^s - 1), the midpoint m = y(1/2) gives s = 2·ln((1 - m) / m).</remarks>
    public static double RefineExponentialSlope(double slope, double rSquared, double midpoint)
    {
        if (rSquared >= 0.99d || midpoint <= 0.0d || midpoint >= 1.0d)
            return slope;

        return 2.0d * (Math.Log(1.0d - midpoint) - Math.Log(midpoint));
    }

    /// <summary>Solves y = x^p for the exponent that maps the central rank to the midpoint value.</summary>
    /// <remarks>Odd counts use the closed form p = ln(m) / ln(1/2). Even counts refine it with up to three Newton iterations on the mean of the two central ranks.</remarks>
    public static double FitMidpointPowerExponent(double midpoint, int count)
    {
        double exponent = Math.Log(midpoint) / Math.Log(0.5d);
        if (count < 4 || (count & 1) != 0)
            return exponent;

        // Even-sized sets have two central ranks, neither of which is exactly one half.
        double left = (count - 1) / 2 / (count - 1.0d);
        double right = count / 2 / (count - 1.0d);
        double logLeft = Math.Log(left);
        double logRight = Math.Log(right);

        for (int iteration = 0; iteration < 3; iteration++)
        {
            double leftValue = Math.Pow(left, exponent);
            double rightValue = Math.Pow(right, exponent);
            double error = ((leftValue + rightValue) * 0.5d) - midpoint;

            if (Math.Abs(error) <= midpoint * AnalysisConstants.NumericalTolerance)
                break;

            double derivative = ((leftValue * logLeft) + (rightValue * logRight)) * 0.5d;
            exponent -= error / derivative;
        }

        return exponent;
    }

    /// <summary>Fits a power-law exponent by weighted least squares through the origin in log-log space.</summary>
    /// <remarks>Uses up to 256 evenly spaced interior samples instead of every value.</remarks>
    public static double FitValueWeightedPowerExponent<T>(ReadOnlySpan<T> values, in FloatNormalizationContext normalizer, double initialExponent) where T : struct, IFloatingPointIeee754<T>
    {
        int sampleCount = Math.Min(PowerRefinementSampleCount, values.Length - 2);
        double weightedSquares = 0.0d;
        double weightedProducts = 0.0d;

        for (int sample = 0; sample < sampleCount; sample++)
        {
            int index = (int)(((long)(sample + 1) * (values.Length - 1)) / (sampleCount + 1));
            double coordinate = normalizer.Normalize(double.CreateChecked(values[index]));
            if (coordinate <= 0.0d)
                continue;

            double logIndex = Math.Log(index / (values.Length - 1.0d));
            double logValue = Math.Log(coordinate);
            double weight = coordinate * coordinate;
            weightedSquares += weight * logIndex * logIndex;
            weightedProducts += weight * logIndex * logValue;
        }

        // y-squared weights bring log-space fitting closer to original-value least squares.
        return weightedSquares > 0.0d ? weightedProducts / weightedSquares : initialExponent;
    }
}