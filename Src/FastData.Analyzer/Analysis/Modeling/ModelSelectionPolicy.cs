using Genbox.FastData.Analyzer.Analysis.Enums;
using Genbox.FastData.Analyzer.Analysis.Helpers;

namespace Genbox.FastData.Analyzer.Analysis.Modeling;

internal static class ModelSelectionPolicy
{
    internal const double MinimumRecognitionScore = 0.65d;

    public static ModelFit Select(ReadOnlySpan<ModelFit> candidates)
    {
        // Other has zero scores, so the first qualified candidate always replaces it.
        ModelFit best = ModelFitHelper.NoFit(ModelType.Other);

        foreach (ModelFit candidate in candidates)
        {
            if (candidate.RecognitionScore >= MinimumRecognitionScore && ModelFitHelper.IsBetter(candidate, best))
                best = candidate;
        }

        return best;
    }
}