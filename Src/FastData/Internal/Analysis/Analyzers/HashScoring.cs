using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Misc;

namespace Genbox.FastData.Internal.Analysis.Analyzers;

internal static class HashScoring
{
    internal static int Count<TEvaluator>(byte[][] keys, int[] buckets, TEvaluator evaluator) where TEvaluator : IHashEvaluator
    {
        BucketIndex bucketIndex = new BucketIndex(buckets.Length);
        int collisions = 0;

        foreach (byte[] key in keys)
            collisions += Occupy(ref buckets[bucketIndex.Get(evaluator.Evaluate(key, key.Length))]);

        Array.Clear(buckets);
        return collisions;
    }

    internal static int Count(ReadOnlySpan<ulong> hashCodes, int[] buckets)
    {
        BucketIndex bucketIndex = new BucketIndex(buckets.Length);
        int collisions = 0;

        foreach (ulong hashCode in hashCodes)
            collisions += Occupy(ref buckets[bucketIndex.Get(hashCode)]);

        Array.Clear(buckets);
        return collisions;
    }

    internal static int CountVerified(byte[][] keys, int[] buckets, StringHashFunc function, ReadOnlySpan<ulong> expected)
    {
        if (keys.Length != expected.Length)
            throw new ArgumentException("Each key must have one expected hash code.", nameof(expected));

        BucketIndex bucketIndex = new BucketIndex(buckets.Length);
        int collisions = 0;

        try
        {
            for (int i = 0; i < keys.Length; i++)
            {
                byte[] key = keys[i];
                ulong hashCode = function(key, key.Length);

                if (hashCode != expected[i])
                    throw new InvalidOperationException("The projection hash program does not produce the hash codes the search computed.");

                collisions += Occupy(ref buckets[bucketIndex.Get(hashCode)]);
            }

            return collisions;
        }
        finally
        {
            Array.Clear(buckets);
        }
    }

    private static int Occupy(ref int bucket)
    {
        int occupied = bucket;
        bucket = 1;
        return occupied;
    }
}