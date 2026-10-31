using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Stats;

/// <summary>Measured residuals in normalized value coordinates. Zero samples means the transformed fit was unavailable.</summary>
/// <param name="SampleCount">The number of values measured, including endpoints.</param>
/// <param name="RootMeanSquareError">Root mean squared difference between observed and predicted values.</param>
/// <param name="MaximumAbsoluteError">The largest absolute value residual.</param>
/// <param name="MaximumCumulativeResidual">The largest absolute prefix sum of signed residuals divided by the complete sample count; detects sustained directional mismatch.</param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct CurveResidualStats(int SampleCount, double RootMeanSquareError, double MaximumAbsoluteError, double MaximumCumulativeResidual);