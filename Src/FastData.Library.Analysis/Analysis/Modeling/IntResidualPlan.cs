using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Modeling.Evidence;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling;

/// <summary>Decides, before the residual pass, which curves to measure and which can copy residuals from an exactly equal curve.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly struct IntResidualPlan
{
    /// <summary>Creates the plan for one analyzed set.</summary>
    /// <param name="minimumIsOne">Whether the smallest value is one, which makes raw values equal offsets plus one.</param>
    /// <param name="minimumIsPositive">Whether every value is positive, which raw logarithmic models require.</param>
    /// <param name="count">The number of analyzed values.</param>
    /// <param name="curves">The fitted curves, including their refined exponential slopes and normalized power exponent.</param>
    /// <param name="gaps">The gap statistics used to rule out curves whose gap shape cannot match.</param>
    public IntResidualPlan(bool minimumIsOne, bool minimumIsPositive, int count, in IntCurveEvidence curves, in IntGapStats gaps)
    {
        // With a minimum of one, raw models share the offset residuals. Raw models are otherwise measured only for positive values.
        ReuseOffsetForRaw = minimumIsOne;
        bool hasRawModels = minimumIsPositive && !minimumIsOne;

        // Exact identities permit sharing the linear residuals; approximate equality would change predictions.
        bool identityLine = IsExactlyOne(curves.LinearRegression.Slope) && curves.LinearRegression.Intercept.Equals(0.0d);
        IdentityPower = IsExactlyOne(curves.NormalizedPowerExponent);
        ReuseLinearForOffsetExponential = count >= 3 && identityLine && curves.OffsetExponentialSlope.Equals(0.0d);
        ReuseLinearForRawExponential = hasRawModels && count >= 3 && identityLine && curves.RawExponentialSlope.Equals(0.0d);
        ReuseLinearForNormalizedPowerLaw = count >= 4 && identityLine && IdentityPower;

        // Keep offset residuals as the diagnostic fallback. Other variants cannot win when their gap shape guarantees a zero score.
        MeasureOffsetExponential = curves.OffsetExponentialRegression.Count >= 3 && !ReuseLinearForOffsetExponential;
        MeasureRawExponential = hasRawModels && gaps.Last == gaps.Max && curves.RawExponentialRegression.Count >= 3 && !ReuseLinearForRawExponential;
        MeasureNormalizedPowerLaw = count >= 4 && curves.NormalizedPowerExponent > 0.0d && IntModelScorer.PowerLawGapShapeMatches(curves.NormalizedPowerExponent, in gaps) && !ReuseLinearForNormalizedPowerLaw;
        MeasureOffsetPowerLaw = curves.OffsetPowerLawRegression.Count >= 4;
        MeasureRawPowerLaw = MeasureOffsetPowerLaw && hasRawModels && IntModelScorer.PowerLawGapShapeMatches(curves.RawPowerLawRegression.Slope, in gaps) && curves.RawPowerLawRegression.Count >= 4;
    }

    public bool ReuseOffsetForRaw { get; }
    public bool ReuseLinearForOffsetExponential { get; }
    public bool ReuseLinearForRawExponential { get; }
    public bool ReuseLinearForNormalizedPowerLaw { get; }

    /// <summary>Gets whether the normalized power curve is the identity, so its predictions are the index coordinates.</summary>
    public bool IdentityPower { get; }

    public bool MeasureOffsetExponential { get; }
    public bool MeasureRawExponential { get; }
    public bool MeasureNormalizedPowerLaw { get; }
    public bool MeasureOffsetPowerLaw { get; }

    /// <summary>Gets whether the raw power law is measured. It is only measured alongside the offset power law, which supplies the shared log index.</summary>
    public bool MeasureRawPowerLaw { get; }

    [SuppressMessage("Reliability", "S1244:Floating point numbers should not be tested for equality", Justification = "Exact identities allow sharing predictions; a tolerance would change the measured residuals.")]
    private static bool IsExactlyOne(double value) => value.Equals(1.0d);
}