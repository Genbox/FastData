using Genbox.FastData.Library.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Modeling;

namespace Genbox.FastData.Library.Analysis.Tests.Modeling;

public class ModelFitSetTests
{
    [Fact]
    public void SelectedModel_BestCandidateBelowMinimumRecognition_SelectsQualifiedCandidate()
    {
        ModelFit unqualified = new ModelFit(ModelType.Linear, 1.0d, ModelSelectionPolicy.MinimumRecognitionScore - (AnalysisConstants.NumericalTolerance / 2.0d));
        ModelFit qualified = new ModelFit(ModelType.Exponential, ModelSelectionPolicy.MinimumRecognitionScore, ModelSelectionPolicy.MinimumRecognitionScore);
        ModelFitSet models = new ModelFitSet(unqualified, qualified);

        Assert.Equal(unqualified, models.BestCandidate);
        Assert.Equal(qualified, models.SelectedModel);
    }

    [Fact]
    public void SelectedModel_NoRecognizedCandidate_ReturnsUnscoredOther()
    {
        ModelFitSet models = new ModelFitSet(new ModelFit(ModelType.Linear, 0.40d, 0.40d));
        ModelFit expected = new ModelFit(ModelType.Other, 0.0d, 0.0d);

        Assert.Equal(expected, models.SelectedModel);
    }

    [Fact]
    public void SelectedModel_CandidateAtMinimumRecognitionScore_SelectsCandidate()
    {
        ModelFit candidate = new ModelFit(ModelType.Linear, 0.65d, 0.65d);
        ModelFitSet models = new ModelFitSet(candidate);

        Assert.Equal(candidate, models.SelectedModel);
    }

    [Fact]
    public void RecognitionMargin_CompetingCandidates_ReturnsScoreGap()
    {
        ModelFitSet models = new ModelFitSet(new ModelFit(ModelType.Linear, 0.95d, 0.90d), new ModelFit(ModelType.PowerLaw, 0.92d, 0.88d));

        Assert.Equal(ModelType.Linear, models.SelectedModel.Type);
        Assert.Equal(0.02d, models.RecognitionMargin, 12);
    }

    [Theory]
    [InlineData(0.99d, 0.99d, 0.90d, 1.0d, ModelType.Linear)]
    [InlineData(0.80d, 0.80d, 0.80d - (AnalysisConstants.NumericalTolerance / 2.0d), 0.90d, ModelType.Exponential)]
    public void SelectedModel_DifferentOrNearlyEqualRecognitionScores_UsesScoreOnlyAsTieBreaker(double firstRecognitionScore, double firstScore, double secondRecognitionScore, double secondScore, ModelType expectedType)
    {
        ModelFit first = new ModelFit(ModelType.Linear, firstScore, firstRecognitionScore);
        ModelFit second = new ModelFit(ModelType.Exponential, secondScore, secondRecognitionScore);
        ModelFitSet models = new ModelFitSet(first, second);
        ModelFit expected = expectedType == first.Type ? first : second;

        Assert.Equal(expected, models.SelectedModel);
        Assert.Equal(expected, models.BestCandidate);
    }
}