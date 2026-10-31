using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling;

/// <summary>Keeps a curve's score and measured residuals together through variant selection.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct CurveFit(ModelFit Fit, CurveResidualStats Residuals)
{
    public static CurveFit SelectBest(params ReadOnlySpan<CurveFit> candidates)
    {
        CurveFit best = candidates[0];

        for (int i = 1; i < candidates.Length; i++)
        {
            CurveFit candidate = candidates[i];
            if (ModelFitHelper.IsBetter(candidate.Fit, best.Fit))
                best = candidate;
        }

        return best;
    }
}