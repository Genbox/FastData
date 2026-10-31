using System.Runtime.InteropServices;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling.Evidence;

/// <summary>The curves fitted during the first pass, with their exponential slopes and normalized power exponent already refined.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct IntCurveEvidence(int ObservationCount, IntRegressionEvidence LinearRegression, IntRegressionEvidence OffsetExponentialRegression, IntRegressionEvidence RawExponentialRegression, IntRegressionEvidence OffsetPowerLawRegression, IntRegressionEvidence RawPowerLawRegression, double OffsetExponentialSlope, double RawExponentialSlope, double NormalizedPowerExponent);