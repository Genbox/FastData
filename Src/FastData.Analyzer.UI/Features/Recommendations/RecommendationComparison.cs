using System.Diagnostics.CodeAnalysis;

namespace Genbox.FastData.Analyzer.UI.Features.Recommendations;

/// <summary>Calculates ranking facts without changing rows or chart state.</summary>
internal static class RecommendationComparison
{
    [SuppressMessage("Major Bug", "S1244:Floating point numbers should not be tested for equality", Justification = "The fastest time is one of the compared values, so exact equality identifies the candidates that have it.")]
    internal static RecommendationRanking[] Calculate(IReadOnlyList<RecommendationMetrics> candidates)
    {
        RecommendationMetrics[] exact = candidates.Where(static candidate => !candidate.IsApproximate).ToArray();
        RecommendationMetrics[] complete = exact.Where(static candidate => candidate.HasCompleteMemory).ToArray();
        long? smallest = complete.Length == 0 ? null : complete.Min(static candidate => candidate.GeneratedBytes);
        RecommendationMetrics[] timed = exact.Where(static candidate => candidate.NanosecondsPerQuery.HasValue).ToArray();
        double? fastest = timed.Length == 0 ? null : timed.Min(static candidate => candidate.NanosecondsPerQuery!.Value);
        RecommendationMetrics[] comparable = timed.Where(static candidate => candidate.HasCompleteMemory).ToArray();
        double? bestCost = comparable.Where(static candidate => candidate.GeneratedBytes > 0 && candidate.NanosecondsPerQuery > 0)
                                     .Select(static candidate => (double?)(candidate.GeneratedBytes * candidate.NanosecondsPerQuery!.Value)).Min();

        long[] sizes = candidates.Select(static candidate => candidate.GeneratedBytes).Where(static bytes => bytes > 0).ToArray();
        double minLog = sizes.Length == 0 ? 0.0d : Math.Log(sizes.Min());
        double maxLog = sizes.Length == 0 ? 0.0d : Math.Log(sizes.Max());
        double slowest = timed.Length == 0 ? 0.0d : timed.Max(static candidate => candidate.NanosecondsPerQuery!.Value);
        RecommendationRanking[] rankings = new RecommendationRanking[candidates.Count];

        for (int i = 0; i < candidates.Count; i++)
        {
            RecommendationMetrics candidate = candidates[i];
            bool isComparable = !candidate.IsApproximate && candidate.HasCompleteMemory && candidate.NanosecondsPerQuery.HasValue;
            bool isParetoOptimal = isComparable && !comparable.Any(other => other.NanosecondsPerQuery!.Value <= candidate.NanosecondsPerQuery!.Value && other.GeneratedBytes <= candidate.GeneratedBytes && (other.NanosecondsPerQuery.Value < candidate.NanosecondsPerQuery.Value || other.GeneratedBytes < candidate.GeneratedBytes));

            // Sizes span orders of magnitude, so bars use a log scale with a visible minimum.
            double size = 1.0d;

            if (candidate.GeneratedBytes <= 0)
                size = 0.0d;
            else if (maxLog > minLog)
                size = 0.08d + ((0.92d * (Math.Log(candidate.GeneratedBytes) - minLog)) / (maxLog - minLog));

            double time = 0.0d;
            if (candidate.NanosecondsPerQuery is {} nanoseconds && slowest > 0.0d)
                time = Math.Min(1.0d, nanoseconds / slowest);

            bool isFastest = !candidate.IsApproximate && fastest.HasValue && candidate.NanosecondsPerQuery == fastest;
            bool isSmallest = !candidate.IsApproximate && smallest.HasValue && candidate.HasCompleteMemory && candidate.GeneratedBytes == smallest;
            rankings[i] = new RecommendationRanking(isFastest,
                isSmallest,
                isParetoOptimal,
                size,
                time,
                isComparable && candidate.GeneratedBytes > 0 && candidate.NanosecondsPerQuery > 0 && bestCost.HasValue
                    ? bestCost.Value / (candidate.GeneratedBytes * candidate.NanosecondsPerQuery.Value)
                    : null);
        }

        return rankings;
    }
}