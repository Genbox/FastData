using System.Linq.Expressions;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Helpers;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Abstracts;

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

    internal Candidate Run(IStringHash stringHash, Func<Expression, double>? extraFitness = null, StringHashFunc? evaluate = null)
    {
        Expression<StringHashFunc> expression = stringHash.GetExpression();
        StringHashFunc function = evaluate ?? expression.Compile();
        int collisions = HashScoring.Count(EncodedData, _buckets, new DelegateHashEvaluator(function));
        return Finish(stringHash, expression, extraFitness, collisions, evaluate == null ? function : null);
    }

    internal Candidate RunBatch(IStringHash stringHash, IHashEvaluator evaluator, Func<Expression, double>? extraFitness = null)
    {
        Expression<StringHashFunc> expression = stringHash.GetExpression();
        int collisions = evaluator.CountCollisions(EncodedData, _buckets);
        return Finish(stringHash, expression, extraFitness, collisions, null);
    }

    private Candidate Finish(IStringHash stringHash, Expression<StringHashFunc> expression, Func<Expression, double>? extraFitness, int collisions, StringHashFunc? compiled)
    {
        double fitness = (_capacity - collisions) / (double)_capacity;

        if (extraFitness != null)
            fitness = (fitness + extraFitness(expression)) * 0.5;

        // A scoring evaluator interprets the hash; only a delegate compiled from the expression is kept for benchmarking.
        return new Candidate(stringHash, fitness, collisions, expression, compiled);
    }
}