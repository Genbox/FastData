using Genbox.FastData.Enums;
using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Analysis;
using Genbox.FastData.Internal.Analysis.Analyzers;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Internal.Misc;
using Genbox.FastData.Library.Ir.Building;
using ArraySegment = Genbox.FastData.Internal.Misc.ArraySegment;
using HashIr = Genbox.FastData.Internal.Analysis.Hashing.HashIr;

namespace Genbox.FastData.Tests;

public class HashScoringTests
{
    [Theory]
    [InlineData(7, false)]
    [InlineData(7, true)]
    [InlineData(8, false)]
    [InlineData(8, true)]
    public void RunBatch_RepeatedRuns_CountsCollisionsAndReusesBuckets(int count, bool ignoreCase)
    {
        string[] keys = Enumerable.Range(0, count).Select(static i => $"Prefix-{i % 3:D4}-ABCDEFGHIJKLMNOPQRSTUVWXYZ-abcdefghijklmnopqrstuvwxyz").ToArray();
        Simulator simulator = new Simulator(keys, GeneratorEncoding.Utf8Bytes);
        Mixer mixer = IrFactory.Add;
        Avalanche avalanche = static hash => IrFactory.Xor(hash, IrFactory.ShiftRight(hash, HashIr.Constant(13)));
        ArraySegment[] segments =
        [
            new ArraySegment(2, -1, Alignment.Left),
            new ArraySegment(2, 15, Alignment.Left),
            new ArraySegment(2, 15, Alignment.Right)
        ];

        foreach (ArraySegment segment in segments)
        {
            BruteForceStringHash hash = new BruteForceStringHash(segment, mixer, avalanche) { IgnoreCase = ignoreCase };
            StringHashFunc generated = hash.GetProgram().Compile();
            HashSet<ulong> occupied = new HashSet<ulong>();
            foreach (byte[] bytes in simulator.EncodedData)
                occupied.Add(generated(bytes, bytes.Length) % (uint)count);

            int expected = count - occupied.Count;

            IHashEvaluator evaluator = BruteForceHashEvaluator.CreateFactory(mixer, avalanche, ignoreCase)(segment);
            Candidate first = simulator.RunBatch(hash, evaluator);
            Candidate second = simulator.RunBatch(hash, evaluator);
            Assert.Equal(expected, first.Collisions);
            Assert.Equal(first.Collisions, second.Collisions);
            Assert.Equal((count - expected) / (double)count, first.Fitness);
            Assert.Equal(expected, simulator.Run(hash, evaluate: generated).Collisions);
        }
    }
}