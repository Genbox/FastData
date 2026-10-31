using Genbox.FastData.Generators.StringHash.Framework;

namespace Genbox.FastData.Internal.Analysis.Analyzers;

internal readonly struct DelegateHashEvaluator(StringHashFunc function) : IHashEvaluator
{
    public ulong Evaluate(byte[] data, int length) => function(data, length);
    public int CountCollisions(byte[][] keys, int[] buckets) => HashScoring.Count(keys, buckets, this);
}