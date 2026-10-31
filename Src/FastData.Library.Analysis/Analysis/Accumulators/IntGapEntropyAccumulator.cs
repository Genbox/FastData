using System.Runtime.InteropServices;
using Genbox.FastData.Library.Analysis.Analysis.Enums;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Accumulators;

/// <summary>Estimates the Shannon entropy of gap frequencies in bounded memory.</summary>
/// <remarks>
/// Frequencies are counted exactly in a <see cref="Dictionary{TKey,TValue}" /> until more than <see cref="ExactDistinctLimit" /> distinct gaps
/// appear. The dictionary is then folded into a fixed array of <see cref="HashBucketCount" /> buckets indexed by the SplitMix64 finalizer.
/// Collisions merge frequencies, so the hashed estimate never exceeds the exact entropy.
/// </remarks>
internal sealed class IntGapEntropyAccumulator
{
    internal const int ExactDistinctLimit = 256;
    internal const int HashBucketCount = 4096;

    private Dictionary<ulong, int>? _exactFrequencies = new Dictionary<ulong, int>();
    private int[]? _hashBuckets;
    private int _observationCount;

    public void Update(ulong value)
    {
        _observationCount++;

        if (_hashBuckets != null)
        {
            int bucketIndex = GetBucketIndex(value);
            _hashBuckets[bucketIndex]++;
            return;
        }

        Dictionary<ulong, int> exactFrequencies = _exactFrequencies!;
        ref int frequency = ref CollectionsMarshal.GetValueRefOrAddDefault(exactFrequencies, value, out bool exists);
        frequency++;

        if (!exists && exactFrequencies.Count > ExactDistinctLimit)
            TransitionToHashedBuckets(exactFrequencies);
    }

    public EntropyStats Complete()
    {
        if (_hashBuckets == null)
        {
            double exactEntropy = MathHelper.CalculateEntropy(_exactFrequencies!.Values, _observationCount);
            return new EntropyStats(exactEntropy, MathHelper.NormalizeEntropy(exactEntropy, _observationCount), EntropyEstimationMode.Exact);
        }

        double entropy = MathHelper.CalculateEntropy(_hashBuckets.AsSpan(), _observationCount);
        int entropyDomain = Math.Min(_observationCount, HashBucketCount);
        return new EntropyStats(entropy, MathHelper.NormalizeEntropy(entropy, entropyDomain), EntropyEstimationMode.HashedBuckets);
    }

    private void TransitionToHashedBuckets(Dictionary<ulong, int> exactFrequencies)
    {
        int[] hashBuckets = new int[HashBucketCount];

        foreach ((ulong value, int frequency) in exactFrequencies)
        {
            int bucketIndex = GetBucketIndex(value);
            hashBuckets[bucketIndex] += frequency;
        }

        _hashBuckets = hashBuckets;
        _exactFrequencies = null;
    }

    private static int GetBucketIndex(ulong value)
    {
        ulong hash = MathHelper.MixSplitMix64(value);
        return (int)(hash & (HashBucketCount - 1));
    }
}