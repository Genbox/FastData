using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling.Evidence;

/// <summary>The residuals measured for each <see cref="IntCurveEvidence" /> curve during the second pass.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct IntCurveResiduals(CurveResidualStats Linear, CurveResidualStats OffsetExponential, CurveResidualStats RawExponential, CurveResidualStats NormalizedPowerLaw, CurveResidualStats OffsetPowerLaw, CurveResidualStats RawPowerLaw);