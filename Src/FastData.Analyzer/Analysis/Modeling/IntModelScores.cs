using System.Runtime.InteropServices;
using Genbox.FastData.Analyzer.Analysis.Stats;

namespace Genbox.FastData.Analyzer.Analysis.Modeling;

/// <summary>Integer model candidates together with the residuals of the exponential and power-law variants they selected.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct IntModelScores(ModelFitSet Models, CurveResidualStats ExponentialResiduals, CurveResidualStats PowerLawResiduals);