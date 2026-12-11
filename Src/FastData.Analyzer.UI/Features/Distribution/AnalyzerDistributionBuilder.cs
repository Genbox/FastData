using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Genbox.FastData.Library.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Normalization;
using Genbox.FastData.Library.Analysis.Stats;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;

namespace Genbox.FastData.Analyzer.UI.Features.Distribution;

internal static class AnalyzerDistributionBuilder
{
    internal static DistributionDisplayData CreateIntegerDisplayData<T>(ReadOnlySpan<T> values, DistributionDisplayOptions options)
        where T : struct, IBinaryInteger<T>, IFormattable
    {
        CancellationToken token = options.Token;
        token.ThrowIfCancellationRequested();
        UInt128 domainSize = EqualRangeBucketAccumulator.CalculateIntegerDomainCardinality(values);
        DistributionBucketCountSelection selection = DistributionBucketCountSelector.Select(options.BucketCount, values.Length, domainSize);

        T minimum = values[0];
        EqualRangeBucketAccumulator accumulator = new EqualRangeBucketAccumulator(selection.EffectiveBucketCount, domainSize);
        accumulator.AccumulateSortedIntegers(values, minimum, token);
        EqualRangeBucketStats stats = accumulator.Snapshot();
        ValueDistributionBucketViewModel[] buckets = CreateIntegerBuckets(minimum, accumulator, stats, token);

        token.ThrowIfCancellationRequested();
        SummaryStatViewModel[] cards = CreateStats(buckets, selection, stats);
        return new DistributionDisplayData(buckets, cards, selection);
    }

    [SuppressMessage("Major Bug", "S1244:Floating point numbers should not be tested for equality", Justification = "Only identical bucket endpoints receive a single-value axis label.")]
    internal static DistributionDisplayData CreateFloatingPointUniqueDisplayData<T>(ReadOnlySpan<T> values, DistributionDisplayOptions options)
        where T : struct, IFloatingPointIeee754<T>, IFormattable
    {
        CancellationToken token = options.Token;
        token.ThrowIfCancellationRequested();
        int valueCount = values.Length;
        DistributionBucketCountSelection selection = DistributionBucketCountSelector.Select(options.BucketCount, valueCount, UInt128.MaxValue);
        int bucketCount = selection.EffectiveBucketCount;

        double minimum = double.CreateChecked(values[0]);
        double maximum = double.CreateChecked(values[^1]);
        EqualRangeBucketAccumulator accumulator = new EqualRangeBucketAccumulator(bucketCount);
        FloatNormalizationContext normalizer = new FloatNormalizationContext(minimum, maximum);
        accumulator.AccumulateSortedFloatingPointValues(values, in normalizer, token);

        EqualRangeBucketStats stats = accumulator.Snapshot();
        ValueDistributionBucketViewModel[] buckets = new ValueDistributionBucketViewModel[bucketCount];

        for (int i = 0; i < bucketCount; i++)
        {
            token.ThrowIfCancellationRequested();
            double start = accumulator.GetFloatingPointBucketStart(minimum, maximum, i);
            double end = accumulator.GetFloatingPointBucketEnd(minimum, maximum, i);
            (string formattedStart, string formattedEnd) = AnalyzerNumberFormat.FormatFloatingPointRange<T>(start, end);
            string exactRange = $"{AnalyzerNumberFormat.FormatFloatingPointExact(T.CreateChecked(start))} - {AnalyzerNumberFormat.FormatFloatingPointExact(T.CreateChecked(end))}";
            int count = accumulator.Counts[i];
            buckets[i] = CreateBucket(i, $"{formattedStart} - {formattedEnd}", exactRange, count, stats, start.Equals(end) ? formattedStart : null);
        }

        SummaryStatViewModel[] cards = CreateStats(buckets, selection, stats);
        return new DistributionDisplayData(buckets, cards, selection);
    }

    public static DistributionDisplayData CreateStringDisplayData(StringLengthStats utf8Lengths, DistributionDisplayOptions options)
    {
        CancellationToken token = options.Token;
        token.ThrowIfCancellationRequested();
        UInt128 domainSize = CalculateStringLengthDomainCardinality(utf8Lengths);
        DistributionBucketCountSelection selection = DistributionBucketCountSelector.Select(options.BucketCount, utf8Lengths.Count, domainSize);
        ValueDistributionBucketViewModel[] buckets;
        EqualRangeBucketStats stats = default;

        if (utf8Lengths.Count == 0 || selection.EffectiveBucketCount == 0)
            buckets = [];
        else
        {
            EqualRangeBucketAccumulator accumulator = new EqualRangeBucketAccumulator(selection.EffectiveBucketCount, domainSize);
            ReadOnlySpan<StringLengthFrequency> frequencies = utf8Lengths.Frequencies.Span;

            for (int frequencyIndex = 0; frequencyIndex < frequencies.Length; frequencyIndex++)
            {
                token.ThrowIfCancellationRequested();
                StringLengthFrequency frequency = frequencies[frequencyIndex];
                UInt128 offset = UInt128.CreateChecked((Int128)frequency.Length - utf8Lengths.Min);
                accumulator.UpdateSortedInteger(offset, frequency.Count);
            }

            stats = accumulator.Snapshot();
            buckets = CreateIntegerBuckets(utf8Lengths.Min, accumulator, stats, token);
        }

        selection = selection with { EffectiveBucketCount = buckets.Length };
        SummaryStatViewModel[] cards = CreateStats(buckets, selection, stats);
        return new DistributionDisplayData(buckets, cards, selection)
        {
            Title = "UTF-8 length distribution",
            Subtitle = "Equal-range histogram of UTF-8 byte lengths across deduplicated keys."
        };
    }

    private static UInt128 CalculateStringLengthDomainCardinality(StringLengthStats lengths) => lengths.Count == 0 ? UInt128.Zero : UInt128.CreateChecked(lengths.Max - lengths.Min) + UInt128.One;

    private static ValueDistributionBucketViewModel[] CreateIntegerBuckets<T>(T minimum, EqualRangeBucketAccumulator accumulator, EqualRangeBucketStats stats, CancellationToken token)
        where T : struct, IBinaryInteger<T>, IFormattable
    {
        int bucketCount = accumulator.BucketCount;
        ValueDistributionBucketViewModel[] buckets = new ValueDistributionBucketViewModel[bucketCount];

        for (int i = 0; i < bucketCount; i++)
        {
            token.ThrowIfCancellationRequested();
            int count = accumulator.Counts[i];
            BigInteger start = GetValueWithOffset(minimum, accumulator.GetIntegerBucketStart(i));
            BigInteger end = GetValueWithOffset(minimum, accumulator.GetIntegerBucketEnd(i));
            (string range, string? exactRange) = AnalyzerNumberFormat.FormatCompactRange((double)start, start.ToInvariant("N0"), (double)end, end.ToInvariant("N0"));
            buckets[i] = CreateBucket(i, range, exactRange, count, stats, start == end ? AnalyzerNumberFormat.FormatCompact((double)start) ?? start.ToInvariant("N0") : null);
        }

        return buckets;
    }

    private static ValueDistributionBucketViewModel CreateBucket(int index, string range, string? exactRange, int count, EqualRangeBucketStats stats, string? axisLabel) =>
        new ValueDistributionBucketViewModel(index + 1, range, count, count / (double)stats.TotalCount, exactRange, axisLabel);

    private static SummaryStatViewModel[] CreateStats(ValueDistributionBucketViewModel[] buckets, DistributionBucketCountSelection selection, EqualRangeBucketStats bucketStats)
    {
        if (buckets.Length == 0)
            return [];

        int emptyCount = buckets.Length - bucketStats.OccupiedCount;
        ValueDistributionBucketViewModel peakBucket = buckets[bucketStats.PeakIndex];
        double peakShare = bucketStats.TotalCount == 0 ? 0.0d : bucketStats.PeakCount / (double)bucketStats.TotalCount;
        double normalizedEntropy = bucketStats.TotalCount == 0 || buckets.Length <= 1 ? 1.0d : Math.Clamp(bucketStats.Entropy / Math.Log2(buckets.Length), 0.0d, 1.0d);
        int normalizedRequest = selection.RequestedBucketCount.HasValue ? Math.Clamp(selection.RequestedBucketCount.Value, 1, DistributionBucketCountSelector.MaxDistributionBucketCount) : selection.EffectiveBucketCount;
        string bucketValue = buckets.Length == normalizedRequest ? buckets.Length.ToInvariant("N0") : buckets.Length.ToInvariant("N0") + " of " + normalizedRequest.ToInvariant("N0");

        return
        [
            new SummaryStatViewModel("Buckets", bucketValue, Detail: "Equal range buckets."),
            new SummaryStatViewModel("Occupied", $"{bucketStats.OccupiedCount.ToInvariant("N0")} / {buckets.Length.ToInvariant("N0")}", Detail: emptyCount.ToInvariant("N0") + (emptyCount == 1 ? " empty bucket." : " empty buckets.")),
            new SummaryStatViewModel("Peak", peakBucket.Count, Detail: "Bucket " + peakBucket.Bucket + ": " + peakBucket.Range),
            new SummaryStatViewModel("Concentration", peakShare.ToInvariant("P1"), Detail: "Share in the largest bucket."),
            new SummaryStatViewModel("Balance", normalizedEntropy.ToInvariant("P1"), Detail: "100% means evenly spread.")
        ];
    }

    private static BigInteger GetValueWithOffset<T>(T minimum, UInt128 offset) where T : IBinaryInteger<T> => BigInteger.CreateTruncating(minimum) + BigInteger.CreateTruncating(offset);
}