using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling.Evidence;

/// <summary>The residuals measured for each <see cref="FloatCurveEvidence" /> curve during the second pass.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct FloatCurveResiduals(CurveResidualStats Linear, CurveResidualStats Exponential, CurveResidualStats PowerLaw);