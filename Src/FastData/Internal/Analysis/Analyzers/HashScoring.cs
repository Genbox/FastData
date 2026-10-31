using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Internal.Analysis.Analyzers;

internal static class HashScoring
{
    internal static int Count<TEvaluator>(byte[][] keys, int[] buckets, TEvaluator evaluator) where TEvaluator : IHashEvaluator
    {
        BucketIndex bucketIndex = new BucketIndex(buckets.Length);
        int collisions = 0;

        foreach (byte[] key in keys)
        {
            ref int bucket = ref buckets[bucketIndex.Get(evaluator.Evaluate(key, key.Length))];

            // Buckets record occupancy, so each value is either zero or one.
            collisions += bucket;
            bucket = 1;
        }

        Array.Clear(buckets);
        return collisions;
    }
}