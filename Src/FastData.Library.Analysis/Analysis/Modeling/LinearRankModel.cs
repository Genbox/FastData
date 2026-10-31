using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling;

/// <summary>A least-squares predictor of stored-key indexes from normalized value coordinates, measured on every analyzed key.</summary>
/// <param name="ValueCount">The number of sorted unique keys used for fitting and measurement.</param>
/// <param name="Slope">The slope in index units per normalized value unit.</param>
/// <param name="Intercept">The predicted index at normalized coordinate zero.</param>
/// <param name="MeanAbsoluteError">The mean absolute error of rounded, clamped index predictions, in index positions.</param>
/// <param name="MaximumAbsoluteError">The largest observed absolute index error.</param>
/// <remarks>These are in-sample residuals for stored keys, not a bound on absent queries or future data. A membership lookup must still verify equality.</remarks>
[StructLayout(LayoutKind.Auto)]
public readonly record struct LinearRankModel(int ValueCount, double Slope, double Intercept, double MeanAbsoluteError, int MaximumAbsoluteError)
{
    /// <summary>Predicts a stored-key index, rounding to nearest with ties to even and clamping to the analyzed indexes.</summary>
    public int PredictIndex(double normalizedValue) => (int)Math.Clamp(Math.Round((Slope * normalizedValue) + Intercept, MidpointRounding.ToEven), 0.0d, ValueCount - 1.0d);
}