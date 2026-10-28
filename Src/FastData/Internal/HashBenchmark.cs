using System.Diagnostics;
using Genbox.FastData.Config.Analysis;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Analysis;
using Genbox.FastData.Internal.Analysis.Analyzers;
using Genbox.FastData.Internal.Analysis.Properties;
using Microsoft.Extensions.Logging;

namespace Genbox.FastData.Internal;

internal static class HashBenchmark
{
    internal static Candidate GetBestHash(ReadOnlySpan<string> data, StringKeyProperties props, StringAnalyzerConfig cfg, ILoggerFactory factory, GeneratorEncoding encoding, bool includeDefault, bool ignoreCase = false)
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