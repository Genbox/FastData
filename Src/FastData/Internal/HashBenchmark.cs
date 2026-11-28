using System.Diagnostics;
using System.Runtime.InteropServices;
using Genbox.FastData.Config;
using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Analysis;
using Genbox.FastData.Internal.Analysis.Analyzers;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Internal.Analysis.Properties;
using Microsoft.Extensions.Logging;

namespace Genbox.FastData.Internal;

internal static class HashBenchmark
{
    internal static Candidate GetBestHash(ReadOnlySpan<string> data, StringKeyProperties props, StringAnalyzerConfig cfg, ILoggerFactory factory, GeneratorEncoding encoding, bool includeDefault, bool ignoreCase = false, StructureSettings? structureSettings = null)
    {
        Simulator sim = new Simulator(data, encoding);

        //Run each of the analyzers
        List<Candidate> candidates = new List<Candidate>(16);

        //Add the default hash as a candidate when requested
        if (includeDefault)
            candidates.Add(sim.Run(DefaultStringHash.GetInstance(encoding, ignoreCase)));

        if (cfg.PositionLengthAnalyzerConfig != null)
        {
            PositionLengthAnalyzer pla = new PositionLengthAnalyzer(props, cfg.PositionLengthAnalyzerConfig, sim, ignoreCase);
            if (pla.IsAppropriate())
                candidates.AddRange(pla.GetCandidates(data));
        }

        if (cfg.ProjectionAnalyzerConfig != null)
        {
            HashData.CollisionLayout? layout = cfg.Selection == StringHashSelection.CostModel && structureSettings != null ? HashData.GetSelectionLayout(data.Length, structureSettings) : null;
            ProjectionAnalyzer pa = new ProjectionAnalyzer(props, cfg.ProjectionAnalyzerConfig, sim, ignoreCase, layout);
            if (pa.IsAppropriate())
                candidates.AddRange(pa.GetCandidates(data));
        }

        if (cfg.BruteForceAnalyzerConfig != null)
        {
            BruteForceAnalyzer bf = new BruteForceAnalyzer(props, cfg.BruteForceAnalyzerConfig, cfg.SegmentGeneratorConfig, sim, factory.CreateLogger<BruteForceAnalyzer>(), ignoreCase);
            if (bf.IsAppropriate())
                candidates.AddRange(bf.GetCandidates(data));
        }

        if (cfg.GeneticAnalyzerConfig != null)
        {
            GeneticAnalyzer ga = new GeneticAnalyzer(props, cfg.GeneticAnalyzerConfig, cfg.SegmentGeneratorConfig, sim, factory.CreateLogger<GeneticAnalyzer>(), ignoreCase);
            if (ga.IsAppropriate())
                candidates.AddRange(ga.GetCandidates(data));
        }

        if (cfg.GPerfAnalyzerConfig != null)
        {
            GPerfAnalyzer ha = new GPerfAnalyzer(data.Length, props, cfg.GPerfAnalyzerConfig, sim, factory.CreateLogger<GPerfAnalyzer>(), encoding, ignoreCase);
            if (ha.IsAppropriate())
                candidates.AddRange(ha.GetCandidates(data));
        }

        if (cfg.Selection == StringHashSelection.CostModel)
            return GetBestCandidateByCost(candidates, sim, cfg.CollisionTolerancePercent, structureSettings);

        if (cfg.BenchmarkIterations == 0)
            return GetBestCandidate(candidates, Array.Empty<byte>(), 0, 0, cfg.CollisionTolerancePercent);

        // Use a real key so timing reflects actual data-dependent branches.
        byte[] testBytes = new byte[props.LengthData.MaxByteLength];
        string sampleKey = data[data.Length / 2];
        int testLength = StringHelper.GetBytes(sampleKey, testBytes, encoding);
        return GetBestCandidate(candidates, testBytes, testLength, cfg.BenchmarkIterations, cfg.CollisionTolerancePercent);
    }

    internal static Candidate GetBestCandidate(List<Candidate> candidates, byte[] data, int length, int iterations, uint collisionTolerancePercent)
    {
        if (candidates.Count == 0)
            throw new InvalidOperationException("No string hash candidates were produced.");

        int minCollisions = candidates.Min(static candidate => candidate.Collisions);

        // Without timing, preserve exact quality and prefer the fittest hash.
        if (iterations == 0)
            return candidates.Where(candidate => candidate.Collisions == minCollisions).OrderByDescending(static candidate => candidate.Fitness).First();

        // Timing may trade a small increase in collisions for speed.
        long maxCollisions = minCollisions + ((minCollisions * collisionTolerancePercent) / 100);
        Candidate[] qualifying = candidates.Where(candidate => candidate.Collisions <= maxCollisions).ToArray();
        if (qualifying.Length == 1)
            return qualifying[0];

        foreach (Candidate candidate in qualifying)
            Benchmark(data, length, iterations, candidate);

        return qualifying.OrderBy(static candidate => candidate.Time).ThenByDescending(static candidate => candidate.Fitness).First();
    }

    /// <summary>Selects the lowest-cost candidate within collision tolerance, weighted by key length.</summary>
    /// <param name="candidates">The candidates, in the order ties are resolved.</param>
    /// <param name="sim">The simulator that holds the encoded keys.</param>
    /// <param name="collisionTolerancePercent">The maximum percentage increase over the fewest collisions a candidate may have.</param>
    /// <param name="structureSettings">The base and rounded table sizing rules used to count collisions.</param>
    internal static Candidate GetBestCandidateByCost(List<Candidate> candidates, Simulator sim, uint collisionTolerancePercent, StructureSettings? structureSettings)
    {
        if (candidates.Count == 0)
            throw new InvalidOperationException("No string hash candidates were produced.");

        Dictionary<int, int> lengthCounts = new Dictionary<int, int>();
        foreach (byte[] key in sim.EncodedData)
            CollectionsMarshal.GetValueRefOrAddDefault(lengthCounts, key.Length, out _)++;

        // Accumulate weighted costs in the same order regardless of key order.
        KeyValuePair<int, int>[] lengths = lengthCounts.ToArray();
        Array.Sort(lengths, static (left, right) => left.Key.CompareTo(right.Key));

        HashData.CollisionLayout? selectionLayout = structureSettings == null ? null : HashData.GetSelectionLayout(sim.EncodedData.Length, structureSettings);
        int[] collisions = new int[candidates.Count];
        int minCollisions = int.MaxValue;

        for (int i = 0; i < collisions.Length; i++)
        {
            Candidate candidate = candidates[i];
            if (selectionLayout is {} layout)
                collisions[i] = sim.CountCollisions(candidate, layout);
            else
                collisions[i] = candidate.Collisions;

            minCollisions = Math.Min(minCollisions, collisions[i]);
        }

        long maxCollisions = minCollisions + ((minCollisions * collisionTolerancePercent) / 100);
        int best = -1;

        for (int i = 0; i < collisions.Length; i++)
        {
            if (collisions[i] > maxCollisions)
                continue;

            Candidate candidate = candidates[i];
            candidate.Cost = HashCost.EstimateAverage(candidate.Program, lengths, sim.EncodedData.Length);

            // Within the same cost, prefer fewer collisions, then the earlier candidate.
            if (best == -1 || candidate.Cost < candidates[best].Cost || (candidate.Cost <= candidates[best].Cost && collisions[i] < collisions[best]))
                best = i;
        }

        return candidates[best];
    }

    private static void Benchmark(byte[] data, int length, int iterations, Candidate candidate)
    {
        //The candidate has already been benchmarked. Do nothing.
        if (candidate.Time >= double.Epsilon)
            return;

        StringHashFunc func = candidate.GetHashFunc();

        //Warmup
        for (int i = 0; i < iterations; i++)
            func(data, length);

        Stopwatch sw = Stopwatch.StartNew();

        for (int i = 0; i < iterations; i++)
            func(data, length);

        sw.Stop();

        candidate.Time = sw.ElapsedTicks / (double)iterations;
    }
}