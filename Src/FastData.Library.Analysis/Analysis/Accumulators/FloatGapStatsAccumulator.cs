using System.Diagnostics;
using System.Numerics;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Normalization;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Analysis.Accumulators;

/// <summary>Accumulates statistics for normalized floating-point gaps.</summary>
/// <remarks>
/// Mean and variance use Welford's online algorithm. Entropy needs the final mean, so <see cref="Complete{T}" /> makes a second pass over the
/// source values and histograms each gap's ratio to the mean in a stack-allocated array of fixed-width buckets, with one overflow bucket for
/// large ratios. Monotonic consistency counts non-decreasing and non-increasing adjacent gap pairs.
/// </remarks>
internal sealed class FloatGapStatsAccumulator
{
    private const double MaximumBucketedGapRatio = 4.0d;
    private const double GapRatioBucketScale = 16.0d;
    private int _count;
    private double _first;
    private double _last;

    private double _m2;
    private double _max;
    private double _mean;
    private double _min = double.MaxValue;
    private int _nonDecreasingCount;
    private int _nonIncreasingCount;

    public void Update(double gap)
    {
        if (_count > 0 && gap >= _last)
            _nonDecreasingCount++;

        if (_count > 0 && gap <= _last)
            _nonIncreasingCount++;

        if (_count == 0)
            _first = gap;

        _last = gap;
        _min = Math.Min(_min, gap);
        _max = Math.Max(_max, gap);

        // Welford's update retains the centered sum of squares used to derive variance in constant memory.
        _count++;
        double delta = gap - _mean;
        _mean += delta / _count;
        _m2 += delta * (gap - _mean);
    }

    public FloatGapStats Complete<T>(ReadOnlySpan<T> completeValues, in FloatNormalizationContext normalizer, CancellationToken token) where T : struct, IFloatingPointIeee754<T>
    {
        Debug.Assert(_count > 0, "Gap statistics require at least one gap.");
        Debug.Assert(completeValues.Length == _count + 1, "Gap entropy requires the complete original segment.");

        Span<int> frequencies = stackalloc int[AnalysisConstants.FloatGapBucketCount];
        frequencies.Clear();

        // Recompute every source gap and bucket it by the final mean in constant memory.
        if (_mean > 0.0d)
        {
            token.ThrowIfCancellationRequested();
            double previousValue = double.CreateChecked(completeValues[0]);

            for (int gapIndex = 0; gapIndex < _count; gapIndex++)
            {
                if (gapIndex > 0)
                    CancellationHelper.ThrowIfCancellationRequested(gapIndex, token);

                double currentValue = double.CreateChecked(completeValues[gapIndex + 1]);
                double gap = normalizer.NormalizedDistance(previousValue, currentValue);
                double ratio = gap / _mean;
                int bucket = ratio >= MaximumBucketedGapRatio ? frequencies.Length - 1 : (int)(ratio * GapRatioBucketScale);
                frequencies[bucket]++;
                previousValue = currentValue;
            }
        }

        double variance = Math.Max(0.0d, _m2 / _count);
        (double entropy, double normalizedEntropy) = MathHelper.CalculateEntropyStats(frequencies, _count, frequencies.Length);
        double monotonicConsistency = CalculateMonotonicConsistency();
        return new FloatGapStats(_min, _max, _first, _last, _mean, variance, entropy, normalizedEntropy, monotonicConsistency);
    }

    private double CalculateMonotonicConsistency()
    {
        if (_count < 3)
            return 0.0d;

        int consistentCount = _last >= _first ? _nonDecreasingCount : _nonIncreasingCount;
        double ratio = consistentCount / (_count - 1.0d);

        // Treat 50% directional agreement as chance and 90% as conclusive, scaling linearly in between.
        return MathHelper.Clamp01((ratio - 0.5d) / 0.4d);
    }
}