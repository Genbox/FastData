using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling;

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