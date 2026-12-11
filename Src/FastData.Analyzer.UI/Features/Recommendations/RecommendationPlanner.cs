using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Enums;

namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

internal sealed class RecommendationPlanner(IBenchmarkService benchmarkService)
{
    internal async Task PlanAsync(AnalysisResult analysis, BenchmarkDataset dataset, Action<PlannedRecommendation?, int, int> publish, CancellationToken token)
    {
        StructureType[] candidates = dataset.CandidateStructures.Prepend(StructureType.Auto).ToArray();
        HashSet<StructureType> displayed = new HashSet<StructureType>();
        StructureType? automatic = null;

        for (int i = 0; i < candidates.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            StructureType candidate = candidates[i];
            PlannedRecommendation? recommendation = null;

            if (candidate != automatic)
            {
                BenchmarkPlanResult plan;

                try
                {
                    plan = await benchmarkService.PlanAsync(dataset, candidate, token).ConfigureAwait(true);
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !token.IsCancellationRequested)
                {
                    plan = BenchmarkPlanResult.Inapplicable(candidate, exception.Message);
                }

                if (candidate == StructureType.Auto)
                    automatic = plan.ActualStructureId;
                if (!plan.IsApplicable)
                    recommendation = new PlannedRecommendation(plan, candidate, RecommendationTier.Candidate, plan.InapplicableReason ?? "The candidate is unavailable.", false);
                else if (displayed.Add(plan.ActualStructureId!.Value))
                    recommendation = CreateRecommendation(plan, plan.ActualStructureId.Value, analysis.Evidence, candidate == StructureType.Auto);
            }

            token.ThrowIfCancellationRequested();
            publish(recommendation, i + 1, candidates.Length);
        }
    }

    private static PlannedRecommendation CreateRecommendation(BenchmarkPlanResult plan, StructureType structure, RecommendationEvidence evidence, bool isDefault)
    {
        (RecommendationTier tier, string reason) = CreateRationale(plan, structure, evidence);
        string fit = tier == RecommendationTier.Promising ? reason : string.Empty;

        if (isDefault)
        {
            return new PlannedRecommendation(plan, structure, RecommendationTier.FastDataDefault,
                $"FastData selected {RecommendationRowViewModel.FormatStructure(structure)} for this dataset with its effective configuration.{(fit.Length == 0 ? string.Empty : " " + fit)} This identifies the default; it does not claim the fastest measured option.",
                true, fit);
        }

        return new PlannedRecommendation(plan, structure, tier, reason, false);
    }

    private static (RecommendationTier Tier, string Reason) CreateRationale(BenchmarkPlanResult plan, StructureType structure, RecommendationEvidence evidence)
    {
        if (plan.IsApproximate)
        {
            return (RecommendationTier.Approximate,
                    "Approximate membership candidate with possible false positives and no false negatives. Compare it separately from exact structures.");
        }

        if (structure is StructureType.Range or StructureType.BitSet && evidence.HasDenseIntegerDomain)
        {
            return (RecommendationTier.Promising,
                    $"Analyzer heuristics classify the integer domain as dense/range-oriented ({evidence.Density.ToInvariant("P1")} density; {evidence.MultiValueRangeCoverage.ToInvariant("P1")} of values in multi-value runs), which makes this layout worth measuring.");
        }

        if (structure is StructureType.EliasFano or StructureType.RrrBitVector && evidence.IsSparseInteger)
        {
            return (RecommendationTier.Promising,
                    $"Analysis classified the integer keys as sparse with an average contiguous run length of {evidence.AverageRunLength.ToInvariant("N2")}, making a succinct sparse representation worth comparing.");
        }

        if (structure == StructureType.BinarySearchInterpolation && evidence.HasUniformSpread)
        {
            return (RecommendationTier.Promising,
                    "The retained analysis found a uniform spread, a structural match for interpolation search. This evidence does not predict measured lookup speed.");
        }

        if (structure == StructureType.Pgm && evidence.HasLinearModel)
        {
            return (RecommendationTier.Promising,
                    $"Analysis recognized a {evidence.LinearModelName} progression, which supports a PGM comparison. Model recognition describes shape, not lookup speed.");
        }

        if (structure == StructureType.BinarySearch)
            return (RecommendationTier.Baseline, "General exact ordered-search baseline that does not depend on a density or model assumption.");
        if (structure == StructureType.HashTable)
            return (RecommendationTier.Baseline, "General exact hash-table baseline for point membership lookups.");
        if (structure == StructureType.Array)
            return (RecommendationTier.Baseline, $"Direct exact array baseline over {evidence.UniqueCount.ToInvariant("N0")} unique keys.");

        string reason = structure switch
        {
            StructureType.Range => "Exact range layout candidate; analysis did not identify a strongly dense/range-dominated domain, so measure it before choosing.",
            StructureType.BitSet => "Exact bit-set candidate; its generated size exposes the cost of representing this numeric domain.",
            StructureType.BinarySearchInterpolation => "Exact interpolation-search candidate; retained evidence did not identify uniform spread, so treat it as a measured comparison.",
            StructureType.EliasFano or StructureType.RrrBitVector => "Exact succinct numeric candidate; retained analysis did not classify the keys as sparse.",
            StructureType.Pgm => "Exact learned-index candidate; no Linear or PiecewiseLinear model was recognized, so benchmark rather than infer performance.",
            StructureType.HashTableCompact => "Compact exact hash layout candidate for generated-size and timing comparison.",
            StructureType.HashTablePerfect => "Exact perfect-table candidate; use the selected hash and generated memory details to assess its data-dependent layout.",
            StructureType.Hyble => "Exact hash-based layout candidate with data-dependent generated size and lookup behavior.",
            StructureType.SingleValue => "Exact single-value specialization candidate.",
            _ => "Exact generated structure candidate retained for direct size and workload comparison."
        };
        return (RecommendationTier.Candidate, reason);
    }
}