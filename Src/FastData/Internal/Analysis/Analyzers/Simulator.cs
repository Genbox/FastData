using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Internal.Analysis.Analyzers;

internal sealed class Simulator
{
    private readonly int[] _buckets;
    private readonly int _capacity;

    internal Simulator(ReadOnlySpan<string> data, GeneratorEncoding encoding, int capacityFactor = 1)
    {
        _capacity = data.Length * capacityFactor;
        _buckets = new int[_capacity];
        UnitSize = StringHelper.GetSize(encoding);

        Func<string, byte[]> getBytes = StringHelper.GetBytesFunc(encoding);
        EncodedData = new byte[data.Length][];

        for (int i = 0; i < data.Length; i++)
            EncodedData[i] = getBytes(data[i]);
    }

    internal int UnitSize { get; }
    internal byte[][] EncodedData { get; }

    internal Candidate Run(IStringHash stringHash, Func<HashProgram, double>? extraFitness = null, StringHashFunc? evaluate = null)
    {
        HashProgram program = stringHash.GetProgram();
        StringHashFunc function = evaluate ?? program.Compile();
        int collisions = HashScoring.Count(EncodedData, _buckets, new DelegateHashEvaluator(function));
        return Finish(stringHash, program, extraFitness, collisions, evaluate == null ? function : null);
    }

    internal Candidate RunBatch(IStringHash stringHash, IHashEvaluator evaluator, Func<HashProgram, double>? extraFitness = null)
    {
        HashProgram program = stringHash.GetProgram();
        int collisions = evaluator.CountCollisions(EncodedData, _buckets);
        return Finish(stringHash, program, extraFitness, collisions, null);
    }

    /// <summary>Counts bucket collisions for hash codes that were computed outside the simulator, in key order.</summary>
    internal int CountCollisions(ReadOnlySpan<ulong> hashCodes)
    {
        BucketIndex bucketIndex = new BucketIndex(_buckets.Length);
        int collisions = 0;

        foreach (ulong hashCode in hashCodes)
        {
            ref int bucket = ref _buckets[bucketIndex.Get(hashCode)];
            collisions += bucket;
            bucket = 1;
        }

        Array.Clear(_buckets);
        return collisions;
    }

    /// <summary>Computes the hash code of every key with the candidate's compiled program.</summary>
    internal ulong[] GetHashCodes(Candidate candidate)
    {
        StringHashFunc function = candidate.GetHashFunc();
        ulong[] hashCodes = new ulong[EncodedData.Length];

        for (int i = 0; i < hashCodes.Length; i++)
            hashCodes[i] = function(EncodedData[i], EncodedData[i].Length);

        return hashCodes;
    }

    private Candidate Finish(IStringHash stringHash, HashProgram program, Func<HashProgram, double>? extraFitness, int collisions, StringHashFunc? compiled)
    {
        double fitness = (_capacity - collisions) / (double)_capacity;

        if (extraFitness != null)
            fitness = (fitness + extraFitness(program)) * 0.5;

        // A scoring evaluator interprets the hash; only a delegate compiled from the program is kept for benchmarking.
        return new Candidate(stringHash, fitness, collisions, program, compiled);
    }
}