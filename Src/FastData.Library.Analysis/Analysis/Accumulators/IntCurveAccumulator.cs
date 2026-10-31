using System.Numerics;
using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Modeling.Evidence;

namespace Genbox.FastData.Library.Analysis.Analysis.Accumulators;

/// <summary>Fits the integer linear, exponential, and power-law curves in one streaming pass.</summary>
/// <remarks>
/// Uses five <see cref="CenteredRegressionAccumulator" /> instances: linear, semi-log (exponential), and log-log (power-law) regressions, the
/// last two over both min-relative offsets and raw positive values. Logarithms are computed a block at a time with <see cref="VectorMathHelper" />.
/// </remarks>
[StructLayout(LayoutKind.Auto)]
internal struct IntCurveAccumulator<T>(T min) where T : struct, IBinaryInteger<T>
{
    // Sorted input with a positive minimum guarantees every raw value is valid in the logarithmic domain.
    private readonly bool _useRawPositiveModels = min > T.Zero;
    private readonly bool _reuseOffsetModelsAsRaw = min == T.One;
    private CenteredRegressionAccumulator _linearRegression;
    private CenteredRegressionAccumulator _offsetExponentialRegression;
    private CenteredRegressionAccumulator _rawExponentialRegression;
    private CenteredRegressionAccumulator _offsetPowerLawRegression;
    private CenteredRegressionAccumulator _rawPowerLawRegression;

    /// <summary>Computes the logarithms that <see cref="Update" /> needs for a block of consecutive values.</summary>
    /// <param name="block">The values, starting at <paramref name="startIndex" /> in the sorted set.</param>
    /// <param name="startIndex">The index of the first value of the block.</param>
    /// <param name="logOffsets">Receives the logarithm of each value's offset model coordinate.</param>
    /// <param name="logIndices">Receives the logarithm of each value's 1-based index.</param>
    /// <param name="logRawValues">Receives the logarithm of each raw value, when raw models are measured.</param>
    public readonly void CalculateBlockLogs(ReadOnlySpan<T> block, int startIndex, Span<double> logOffsets, Span<double> logIndices, Span<double> logRawValues)
    {
        // Logarithmic fits use either min-relative offsets or raw positive values because log(value) describes a different
        // curve once the sequence is shifted away from 1.
        bool measureRawModels = _useRawPositiveModels && !_reuseOffsetModelsAsRaw;

        for (int j = 0; j < block.Length; j++)
        {
            T value = block[j];
            logOffsets[j] = _reuseOffsetModelsAsRaw ? double.CreateTruncating(value) : 1.0d + MathHelper.CalculateRange(min, value);
            logIndices[j] = startIndex + j + 1.0d;

            if (measureRawModels)
                logRawValues[j] = double.CreateTruncating(value);
        }

        VectorMathHelper.LogInPlace(logOffsets);
        VectorMathHelper.LogInPlace(logIndices);

        if (measureRawModels)
            VectorMathHelper.LogInPlace(logRawValues);
    }

    public void Update(double normalizedIndex, double normalizedOffset, double logOffset, double logIndex, double logRawValue)
    {
        // Fit linear, semi-log, and log-log transforms incrementally. The linear fit uses normalized index and
        // offset coordinates. Offset-based models work even when the raw values include zero or negative values.
        _linearRegression.Add(normalizedIndex, normalizedOffset);
        _offsetExponentialRegression.Add(normalizedIndex, logOffset);
        _offsetPowerLawRegression.Add(logIndex, logOffset);

        if (!_useRawPositiveModels || _reuseOffsetModelsAsRaw)
            return;

        // Raw logarithmic models are only meaningful when every observed value is positive.
        _rawExponentialRegression.Add(normalizedIndex, logRawValue);
        _rawPowerLawRegression.Add(logIndex, logRawValue);
    }

    public readonly (double Slope, double Intercept) FitRankPrediction() => _linearRegression.FitInverseLine(_linearRegression.Count - 1.0d);

    /// <summary>Creates the fitted curves, refining the exponential slopes and fitting the normalized power exponent.</summary>
    /// <param name="midpoint">The normalized coordinate of the central value, used to refine noisy exponential slopes and fit the normalized power exponent.</param>
    public readonly IntCurveEvidence Snapshot(double midpoint)
    {
        IntRegressionEvidence offsetExponential = CreateRegressionEvidence(_offsetExponentialRegression);
        IntRegressionEvidence rawExponential = _reuseOffsetModelsAsRaw ? offsetExponential : CreateRegressionEvidence(_rawExponentialRegression);
        IntRegressionEvidence offsetPowerLaw = CreateRegressionEvidence(_offsetPowerLawRegression);
        int count = _linearRegression.Count;
        IntRegressionEvidence linear = CreateRegressionEvidence(_linearRegression);
        IntRegressionEvidence rawPowerLaw = _reuseOffsetModelsAsRaw ? offsetPowerLaw : CreateRegressionEvidence(_rawPowerLawRegression);
        double offsetExponentialSlope = CurveFitHelper.RefineExponentialSlope(offsetExponential.Slope, offsetExponential.RSquared, midpoint);
        double rawExponentialSlope = CurveFitHelper.RefineExponentialSlope(rawExponential.Slope, rawExponential.RSquared, midpoint);
        double normalizedPowerExponent = 0.0d;
        if (midpoint > 0.0d && midpoint < 1.0d)
            normalizedPowerExponent = CurveFitHelper.FitMidpointPowerExponent(midpoint, count);

        return new IntCurveEvidence(count,
            linear,
            offsetExponential,
            rawExponential,
            offsetPowerLaw,
            rawPowerLaw,
            offsetExponentialSlope,
            rawExponentialSlope,
            normalizedPowerExponent);
    }

    private static IntRegressionEvidence CreateRegressionEvidence(CenteredRegressionAccumulator regression)
    {
        (double slope, double intercept) = regression.FitLine(AnalysisConstants.NumericalTolerance);
        double rSquared = regression.CalculateRSquared(AnalysisConstants.NumericalTolerance);
        return new IntRegressionEvidence(regression.Count, rSquared, slope, intercept);
    }
}