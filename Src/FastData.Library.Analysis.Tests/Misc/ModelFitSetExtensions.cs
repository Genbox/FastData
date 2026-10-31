using Genbox.FastData.Library.Analysis.Analysis.Modeling;

namespace Genbox.FastData.Library.Analysis.Tests.Misc;

internal static class ModelFitSetExtensions
{
    /// <summary>Creates a copy of the set where the candidate of the same model type is replaced.</summary>
    public static ModelFitSet WithCandidate(this ModelFitSet models, ModelFit candidate)
    {
        ModelFit[] candidates = models.Candidates.ToArray();
        int index = Array.FindIndex(candidates, existing => existing.Type == candidate.Type);
        candidates[index] = candidate;
        return new ModelFitSet(candidates);
    }
}