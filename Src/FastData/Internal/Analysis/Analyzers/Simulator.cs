using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;

namespace Genbox.FastData.Internal.Analysis.Analyzers;

internal sealed class Simulator
{
    private readonly int[] _buckets;
    private readonly int _capacity;
    private readonly CancellationToken _token;
    // The token identifies scores from these keys without keeping the simulator alive with the candidate.
    private readonly object _compiledScoreOwner = new object();
    private Dictionary<(Candidate Candidate, HashData.CollisionLayout Layout), int>? _collisionCounts;

    internal Simulator(ReadOnlySpan<string> data, GeneratorEncoding encoding, int capacityFactor = 1, CancellationToken token = default)
    {
        _token = token;
        _capacity = data.Length * capacityFactor;
        _buckets = new int[_capacity];
        UnitSize = StringHelper.GetSize(encoding);

        Func<string, byte[]> getBytes = StringHelper.GetBytesFunc(encoding);
        EncodedData = new byte[data.Length][];

        for (int i = 0; i < data.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            EncodedData[i] = getBytes(data[i]);
        }
    }

    internal int UnitSize { get; }
    internal byte[][] EncodedData { get; }

    internal Candidate Run(IStringHash stringHash, Func<HashProgram, double>? extraFitness = null, StringHashFunc? evaluate = null)
    {
        _token.ThrowIfCancellationRequested();
        HashProgram program = stringHash.GetProgram();
        StringHashFunc function = evaluate ?? program.Compile();
        int collisions = HashScoring.Count(EncodedData, _buckets, new DelegateHashEvaluator(function));
        return Finish(stringHash, program, extraFitness, collisions, evaluate == null ? function : null);
    }

    internal Candidate RunVerified(IStringHash stringHash, ReadOnlySpan<ulong> expected, Func<HashProgram, double>? extraFitness = null)
    {
        _token.ThrowIfCancellationRequested();
        HashProgram program = stringHash.GetProgram();
        StringHashFunc function = program.Compile();
        int collisions = HashScoring.CountVerified(EncodedData, _buckets, function, expected);
        return Finish(stringHash, program, extraFitness, collisions, function);
    }

    internal Candidate RunBatch(IStringHash stringHash, IHashEvaluator evaluator, Func<HashProgram, double>? extraFitness = null) => RunBatch(stringHash, CountCollisions(evaluator), extraFitness);

    internal Candidate RunBatch(IStringHash stringHash, int collisions, Func<HashProgram, double>? extraFitness = null) => Finish(stringHash, stringHash.GetProgram(), extraFitness, collisions, null);

    internal void RememberCollisions(Candidate candidate, HashData.CollisionLayout layout, int collisions)
    {
        _collisionCounts ??= new Dictionary<(Candidate, HashData.CollisionLayout), int>();
        _collisionCounts[(candidate, layout)] = collisions;
    }

    internal int CountCollisions(IHashEvaluator evaluator)
    {
        _token.ThrowIfCancellationRequested();
        return evaluator.CountCollisions(EncodedData, _buckets);
    }

    /// <summary>Counts bucket collisions for hash codes that were computed outside the simulator, in key order.</summary>
    internal int CountCollisions(ReadOnlySpan<ulong> hashCodes)
    {
        _token.ThrowIfCancellationRequested();
        return HashScoring.Count(hashCodes, _buckets);
    }

    internal int CountCollisions(Candidate candidate, HashData.CollisionLayout layout)
    {
        _token.ThrowIfCancellationRequested();
        if (_collisionCounts?.TryGetValue((candidate, layout), out int collisions) == true)
            return collisions;

        if (layout.BaseSize == _capacity && layout.RoundedSize == _capacity && candidate.HasCompiledScoreFrom(_compiledScoreOwner))
            return candidate.Collisions;

        return layout.Measure(GetHashCodes(candidate)).Collisions;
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

    internal double GetFitness(int collisions, double? extraFitness)
    {
        double fitness = (_capacity - collisions) / (double)_capacity;
        return extraFitness is double extra ? (fitness + extra) * 0.5 : fitness;
    }

    private Candidate Finish(IStringHash stringHash, HashProgram program, Func<HashProgram, double>? extraFitness, int collisions, StringHashFunc? compiled)
    {
        // A scoring evaluator interprets the hash; only a delegate compiled from the program is kept for benchmarking.
        return new Candidate(stringHash, GetFitness(collisions, extraFitness?.Invoke(program)), collisions, program, compiled, compiled == null ? null : _compiledScoreOwner);
    }
}