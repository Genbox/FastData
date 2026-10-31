using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Modeling.Evidence;

namespace Genbox.FastData.Library.Analysis.Analysis.Accumulators;

/// <summary>Fits the floating-point linear, exponential, and power-law curves in one streaming pass.</summary>
/// <remarks>
/// Uses three <see cref="CenteredRegressionAccumulator" /> instances: value against rank, log adjacent gap against rank (a shifted exponential
/// has geometric gaps), and log value against log rank. Values arrive in blocks of <see cref="BlockLength" /> so logarithms are computed with
/// <see cref="VectorMathHelper" />.
/// </remarks>
[StructLayout(LayoutKind.Auto)]
internal struct FloatCurveAccumulator(int totalCount)
{
    internal const int BlockLength = 256;

    private CenteredRegressionAccumulator _exponential;
    private CenteredRegressionAccumulator _linear;
    private CenteredRegressionAccumulator _powerLaw;

    public void UpdateBlock(int startIndex, ReadOnlySpan<double> coordinates, ReadOnlySpan<double> normalizedGaps)
    {
        Span<double> logs = stackalloc double[3 * BlockLength];
        Span<double> logIndices = logs[..coordinates.Length];
        Span<double> logCoordinates = logs.Slice(coordinates.Length, coordinates.Length);
        Span<double> logGaps = logs.Slice(2 * coordinates.Length, coordinates.Length);

        for (int j = 0; j < coordinates.Length; j++)
        {
            int valueIndex = startIndex + j;

            // Skipped observations use one so vector logarithms receive only positive inputs.
            logIndices[j] = valueIndex > 0 ? valueIndex / (totalCount - 1.0d) : 1.0d;
            logCoordinates[j] = coordinates[j] > 0.0d ? coordinates[j] : 1.0d;
            logGaps[j] = normalizedGaps[j] > 0.0d ? normalizedGaps[j] : 1.0d;
        }

        VectorMathHelper.LogInPlace(logIndices);
        VectorMathHelper.LogInPlace(logCoordinates);
        VectorMathHelper.LogInPlace(logGaps);

        for (int j = 0; j < coordinates.Length; j++)
        {
            int valueIndex = startIndex + j;
            double indexCoordinate = valueIndex / (totalCount - 1.0d);
            _linear.Add(indexCoordinate, coordinates[j]);

            if (valueIndex == 0)
                continue;

            // A shifted exponential has geometrically changing adjacent gaps regardless of translation.
            if (normalizedGaps[j] > 0.0d)
                _exponential.Add(indexCoordinate, logGaps[j]);

            // Log-log regression identifies y=x^p after both axes are normalized to [0, 1].
            if (coordinates[j] > 0.0d)
                _powerLaw.Add(logIndices[j], logCoordinates[j]);
        }
    }

    public readonly (double Slope, double Intercept) FitRankPrediction() => _linear.FitInverseLine(_linear.Count - 1.0d);

    public readonly (double Slope, double Intercept) FitValuePrediction() => _linear.FitLine();

    /// <summary>Creates the fitted curves, refining the exponential slope.</summary>
    /// <param name="midpoint">The normalized coordinate of the central value, used to refine a noisy exponential slope.</param>
    public readonly FloatCurveEvidence Snapshot(double midpoint)
    {
        double linearRSquared = _linear.CalculateRSquared();
        double exponentialSlope = _exponential.CalculateSlope();
        double exponentialRSquared = _exponential.CalculateRSquared();
        double refinedSlope = CurveFitHelper.RefineExponentialSlope(exponentialSlope, exponentialRSquared, midpoint);
        double powerExponent = _powerLaw.CalculateSlope();

        return new FloatCurveEvidence(_linear.Count, linearRSquared, _exponential.Count, refinedSlope, _powerLaw.Count, powerExponent);
    }
}