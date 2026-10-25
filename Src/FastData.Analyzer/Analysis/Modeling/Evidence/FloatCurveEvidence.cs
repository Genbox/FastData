using System.Runtime.InteropServices;

namespace Genbox.FastData.Analyzer.Analysis.Modeling.Evidence;

/// <summary>The curves fitted during the first pass, with the exponential slope already refined.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct FloatCurveEvidence(int ObservationCount, double LinearRSquared, int ExponentialSampleCount, double ExponentialSlope, int PowerLawSampleCount, double PowerLawExponent);