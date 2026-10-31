using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Misc;
using Genbox.FastData.Internal.Analysis.Properties;
using Genbox.FastData.Internal.Analysis.SegmentGenerators;
using Genbox.FastData.Internal.Helpers;
using Genbox.FastData.Internal.Misc;
using Microsoft.Extensions.Logging;

namespace Genbox.FastData.Internal.Analysis.Analyzers;

internal sealed partial class BruteForceAnalyzer(StringKeyProperties props, BruteForceAnalyzerConfig config, SegmentGeneratorConfig generatorConfig, Simulator sim, ILogger<BruteForceAnalyzer> logger, bool ignoreCase = false) : IStringHashAnalyzer
{
    private static readonly ulong[] Seeds =
    [
        0xFF51AFD7ED558CCD, 0xC4CEB9FE1A85EC53 //Murmur
    ];

    public bool IsAppropriate() => true;

    public IEnumerable<Candidate> GetCandidates(ReadOnlySpan<string> data)
    {
        MinHeap<Candidate> heap = new MinHeap<Candidate>(config.MaxReturned);
        ArraySegment[] segments = SegmentManager.Generate(props, generatorConfig).ToArray();
        Candidate? bestPerfect = null;

        Avalanche[] avalanches = GetAvalanches().ToArray();

        int attempts = 0;

        // Try each hash shape across every likely segment before increasing hash complexity.
        foreach (Mixer mixer in GetMixers())
        {
            if (logger.IsEnabled(LogLevel.Trace))
                LogMixer(logger, ExpressionHelper.Print(mixer));

            for (int i = 0; i < avalanches.Length; i++)
            {
                Avalanche avalanche = avalanches[i];
                if (logger.IsEnabled(LogLevel.Trace))
                    LogAvalanche(logger, ExpressionHelper.Print(avalanche));

                Func<ArraySegment, IHashEvaluator> evaluatorFactory = BruteForceHashEvaluator.CreateFactory(mixer, avalanche, ignoreCase);

                foreach (ArraySegment segment in segments)
                {
                    BruteForceStringHash spec = new BruteForceStringHash(segment, mixer, avalanche, sim.UnitSize) { IgnoreCase = ignoreCase };
                    Candidate current = sim.RunBatch(spec, evaluatorFactory(segment), expression => FitnessHelper.CalculateFitness(props, spec.Segment, expression));

                    // A perfect candidate can score lower than a simple non-perfect one, so keep it outside the heap too.
                    if (current.Collisions == 0 && (bestPerfect == null || current.Fitness > bestPerfect.Fitness))
                        bestPerfect = current;

                    if (heap.Add(current.Fitness, current) && logger.IsEnabled(LogLevel.Debug))
                        LogBetterCandidate(logger, current.Fitness, current.Collisions, ExpressionHelper.Print(mixer), ExpressionHelper.Print(avalanche));

                    attempts++;

                    if (current.Collisions == 0 || heap.HasMaxFitness || attempts >= config.MaxAttempts)
                        return GetResults(heap, bestPerfect);
                }
            }
        }

        return GetResults(heap, bestPerfect);
    }

    private static Candidate[] GetResults(MinHeap<Candidate> heap, Candidate? bestPerfect)
    {
        List<Candidate> results = heap.Items.Select(static x => x.Item2).ToList();

        // Ensure the final selector sees the best perfect candidate even if blended fitness evicted it from the heap.
        if (bestPerfect != null && !results.Exists(candidate => ReferenceEquals(candidate, bestPerfect)))
            results.Add(bestPerfect);

        return results.ToArray();
    }

    // Keep simpler operators first: search order determines which perfect candidate wins.
    private static IEnumerable<Mixer> GetMixers()
    {
        yield return static (_, read) => read;
        yield return Add;
        yield return Subtract;
        yield return ExclusiveOr;
        yield return Multiply;

        for (int shift = 12; shift <= 36; shift++)
        {
            int amount = shift;
            yield return (hash, read) => ExclusiveOr(Or(LeftShift(hash, Constant(amount)), RightShift(hash, Constant(64 - amount))), read);
        }

        for (int shift = 12; shift <= 36; shift++)
        {
            int amount = shift;
            yield return (hash, read) => ExclusiveOr(Or(RightShift(hash, Constant(amount)), LeftShift(hash, Constant(64 - amount))), read);
        }

        for (int shift = 12; shift <= 36; shift++)
        {
            int amount = shift;
            yield return (hash, read) => ExclusiveOr(ExclusiveOr(hash, RightShift(hash, Constant(amount))), read);
        }

        yield return static (hash, read) => ExclusiveOr(Add(Or(Constant(1UL), hash), Multiply(hash, hash)), read);
    }

    private static IEnumerable<Avalanche> GetAvalanches()
    {
        yield return static hash => hash;

        foreach (ulong seed in Seeds)
            yield return hash => Multiply(hash, Constant(seed, typeof(ulong)));

        for (int shift = 12; shift <= 36; shift++)
        {
            int amount = shift;
            yield return hash => ExclusiveOr(hash, RightShift(hash, Constant(amount)));
        }
    }
}