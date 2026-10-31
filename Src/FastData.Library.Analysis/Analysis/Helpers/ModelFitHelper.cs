using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Modeling;

namespace Genbox.FastData.Library.Analysis.Analysis.Helpers;

internal static class ModelFitHelper
{
    public static ModelFit Create(ModelType type, double score, int sampleCount)
    {
        if (!double.IsFinite(score))
            return NoFit(type);

        double normalizedScore = MathHelper.Clamp01(score);
        double recognitionScore = normalizedScore * CalculateSampleWeight(sampleCount);
        return new ModelFit(type, normalizedScore, recognitionScore);
    }

    public static ModelFit NoFit(ModelType type) => new ModelFit(type, 0.0d, 0.0d);

    public static ModelFit SelectBest(params ReadOnlySpan<ModelFit> candidates)
    {
        // Scorers create normalized candidates before selection.
        ModelFit best = candidates[0];

        for (int i = 1; i < candidates.Length; i++)
        {
            ModelFit candidate = candidates[i];

            if (IsBetter(candidate, best))
                best = candidate;
        }

        return best;
    }

    // Near ties use undamped fit quality; exact ties retain the earlier candidate.
    public static bool IsBetter(ModelFit candidate, ModelFit current)
    {
        if (Math.Abs(candidate.RecognitionScore - current.RecognitionScore) <= AnalysisConstants.NumericalTolerance)
            return candidate.Score > current.Score;

        return candidate.RecognitionScore > current.RecognitionScore;
    }

    public static double MaxRecognitionScore(params ReadOnlySpan<ModelFit> candidates)
    {
        double max = 0.0d;

        foreach (ModelFit candidate in candidates)
            max = Math.Max(max, candidate.RecognitionScore);

        return max;
    }

    // The sample weight n/(n+2) approaches one while damping scores from small samples.
    private static double CalculateSampleWeight(int sampleCount) => sampleCount / (sampleCount + 2.0d);
}