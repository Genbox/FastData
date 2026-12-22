using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Internal.Analysis.Misc;
using Genbox.FastData.Internal.Analysis.Properties;
using Genbox.FastData.Internal.Analysis.SegmentGenerators;
using Genbox.FastData.Internal.Helpers;
using Genbox.FastData.Internal.Misc;
using Genbox.FastData.Library.Ir.Building;
using Microsoft.Extensions.Logging;

namespace Genbox.FastData.Internal.Analysis.Analyzers;

using static HashIr;
using static IrFactory;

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
        (ArraySegment Segment, double MaxExtraFitness)[] segments = SegmentManager.Generate(props, generatorConfig).Select(segment => (segment, FitnessHelper.CalculateFitness(props, segment, HashBuildContext.MinimumStringHashNodeCount))).ToArray();
        Candidate? bestPerfect = null;

        Avalanche[] avalanches = GetAvalanches().ToArray();

        int attempts = 0;

        // Try each hash shape across every likely segment before increasing hash complexity.
        foreach (Mixer mixer in GetMixers())
        {
            if (logger.IsEnabled(LogLevel.Trace))
                LogMixer(logger, HashPrinter.Print(mixer));

            for (int i = 0; i < avalanches.Length; i++)
            {
                Avalanche avalanche = avalanches[i];
                if (logger.IsEnabled(LogLevel.Trace))
                    LogAvalanche(logger, HashPrinter.Print(avalanche));

                Func<ArraySegment, IHashEvaluator> evaluatorFactory = BruteForceHashEvaluator.CreateFactory(mixer, avalanche, ignoreCase);

                foreach ((ArraySegment segment, double maxExtraFitness) in segments)
                {
                    int collisions = sim.CountCollisions(evaluatorFactory(segment));

                    if (collisions == 0 || heap.CanAccept(sim.GetFitness(collisions, maxExtraFitness)))
                    {
                        BruteForceStringHash spec = new BruteForceStringHash(segment, mixer, avalanche, sim.UnitSize) { IgnoreCase = ignoreCase };
                        Candidate current = sim.RunBatch(spec, collisions, program => FitnessHelper.CalculateFitness(props, segment, program));

                        // A perfect candidate can score lower than a simple non-perfect one, so keep it outside the heap too.
                        if (collisions == 0)
                            bestPerfect = current;

                        if (heap.Add(current.Fitness, current) && logger.IsEnabled(LogLevel.Debug))
                            LogBetterCandidate(logger, current.Fitness, current.Collisions, HashPrinter.Print(mixer), HashPrinter.Print(avalanche));
                    }

                    attempts++;
                    if (collisions == 0 || heap.HasMaxFitness || attempts >= config.MaxAttempts)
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
        yield return Xor;
        yield return Multiply;

        for (int shift = 12; shift <= 36; shift++)
        {
            int amount = shift;
            yield return (hash, read) => Xor(RotateLeft(hash, amount), read);
        }

        for (int shift = 12; shift <= 36; shift++)
        {
            int amount = shift;
            yield return (hash, read) => Xor(RotateRight(hash, amount), read);
        }

        for (int shift = 12; shift <= 36; shift++)
        {
            int amount = shift;
            yield return (hash, read) => Xor(XorShift(hash, amount), read);
        }

        yield return static (hash, read) => Xor(MixSquare(hash), read);
    }

    private static IEnumerable<Avalanche> GetAvalanches()
    {
        yield return static hash => hash;

        foreach (ulong seed in Seeds)
            yield return hash => Multiply(hash, Constant(seed));

        for (int shift = 12; shift <= 36; shift++)
        {
            int amount = shift;
            yield return hash => XorShift(hash, amount);
        }
    }
}