using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;

namespace Genbox.FastData.Library.Analysis.Analysis.Modeling;

/// <summary>Owns an immutable set of concrete model candidates and its policy-selected result.</summary>
public sealed class ModelFitSet
{
    private readonly ModelFit[] _candidates;

    internal ModelFitSet(params ModelFit[] candidates)
    {
        // Take ownership of normalized candidates supplied in canonical model order.
        _candidates = candidates;
        BestCandidate = ModelFitHelper.SelectBest(_candidates);
        SelectedModel = ModelSelectionPolicy.Select(_candidates);
        double runnerUp = 0.0d;

        foreach (ModelFit candidate in _candidates)
        {
            if (candidate.Type != BestCandidate.Type)
                runnerUp = Math.Max(runnerUp, candidate.RecognitionScore);
        }

        RecognitionMargin = Math.Max(0.0d, BestCandidate.RecognitionScore - runnerUp);
    }

    /// <summary>Gets the concrete candidates in canonical <see cref="ModelType" /> order.</summary>
    public ReadOnlySpan<ModelFit> Candidates => _candidates;

    /// <summary>Gets the strongest concrete candidate without applying recognition policy.</summary>
    public ModelFit BestCandidate { get; }

    /// <summary>Gets the result of applying recognition policy to the concrete candidates.</summary>
    public ModelFit SelectedModel { get; }

    /// <summary>Gets the gap between the best candidate's recognition score and the strongest competitor. Small margins indicate competing explanations, not statistical uncertainty.</summary>
    public double RecognitionMargin { get; }

    /// <summary>Gets the candidate for a model, or a zero fit when the model is not part of this set.</summary>
    internal ModelFit GetCandidate(ModelType type)
    {
        foreach (ModelFit candidate in _candidates)
        {
            if (candidate.Type == type)
                return candidate;
        }

        return ModelFitHelper.NoFit(type);
    }
}