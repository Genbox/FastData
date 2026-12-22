using System.Globalization;
using System.Numerics;
using Genbox.FastData.Analyzer.UI.Analysis;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;
using Genbox.FastData.Library.Analysis.Reports;
using Genbox.FastData.Library.Analysis.Stats;

namespace Genbox.FastData.Analyzer.UI.Features.Bits;

internal static class BitsProjector
{
    public static BitsTabData CreateData<T>(IntAnalysisReport<T> analysis, CancellationToken token)
        where T : struct, IBinaryInteger<T>
    {
        SummaryStatGroupViewModel[] statGroups = CreateBitStatGroups(analysis);
        BitStatusViewModel[] status = CreateBitStatus(analysis.Bits);
        LowByteBucketViewModel[] lowByteHeatmap = CreateLowByteHeatmap(analysis.Bits.LowByteCounts.Span, analysis.Values.Count);
        token.ThrowIfCancellationRequested();
        BitDistributionBucketViewModel[] valueBits = CreateBitDistribution(analysis);
        BitDistributionBucketViewModel[] deltaBits = CreateDeltaBitDistribution(analysis);
        PopcountBucketViewModel[] popcounts = CreatePopcountDistribution(analysis.Bits.PopCountCounts.Span, analysis.Values.Count);
        return new BitsTabData(statGroups,
            status,
            lowByteHeatmap,
            valueBits,
            deltaBits,
            popcounts);
    }

    private static SummaryStatGroupViewModel[] CreateBitStatGroups<T>(IntAnalysisReport<T> analysis) =>
    [
        new SummaryStatGroupViewModel("Overview", [
            new SummaryStatViewModel("Bit width", analysis.Bits.BitWidth.ToInvariant("N0")),
            new SummaryStatViewModel("Variable bits", analysis.Bits.VariableBitCount.ToInvariant("N0")),
            new SummaryStatViewModel("Trailing zero alignment", analysis.Bits.TrailingZeroAlignment.ToInvariant("N0")),
            new SummaryStatViewModel("Has constant bits", analysis.Bits.HasConstantBits ? "Yes" : "No"),
            new SummaryStatViewModel("Bits needed for offset", analysis.RequiredOffsetBitWidth.ToInvariant("N0")),
            new SummaryStatViewModel("Bits needed for index", analysis.RequiredIndexBitWidth.ToInvariant("N0"))
        ]),
        new SummaryStatGroupViewModel("Entropy", [
            new SummaryStatViewModel("Delta bit entropy", analysis.Gaps.DeltaBitEntropy.ToInvariant("N2")),
            new SummaryStatViewModel("Delta bit randomness", analysis.NormalizedDeltaBitEntropy.ToInvariant("P2")),
            new SummaryStatViewModel("Low-bit entropy", analysis.Bits.LowBitsEntropy.ToInvariant("N2")),
            new SummaryStatViewModel("Low-bit randomness", analysis.Bits.NormalizedLowBitsEntropy.ToInvariant("P2"))
        ]),
        new SummaryStatGroupViewModel("Masks", [
            new SummaryStatViewModel("Used", FormatBitMask(analysis.Bits.UsedBitMask, analysis.Bits.BitWidth)),
            new SummaryStatViewModel("Always set", FormatBitMask(analysis.Bits.AlwaysSetBitMask, analysis.Bits.BitWidth)),
            new SummaryStatViewModel("Always clear", FormatBitMask(analysis.Bits.AlwaysClearBitMask, analysis.Bits.BitWidth)),
            new SummaryStatViewModel("Constant", FormatBitMask(analysis.Bits.ConstantBitMask, analysis.Bits.BitWidth))
        ])
    ];

    private static BitStatusViewModel[] CreateBitStatus(IntBitStats bits)
    {
        BitStatusViewModel[] statuses = new BitStatusViewModel[bits.BitWidth];

        for (int bit = 0; bit < statuses.Length; bit++)
        {
            ulong mask = 1UL << bit;
            BitStatusKind kind;

            if (bit >= bits.SignificantBitWidth)
                kind = BitStatusKind.Unused;
            else if ((bits.AlwaysSetBitMask & mask) != 0UL)
                kind = BitStatusKind.AlwaysSet;
            else if ((bits.UsedBitMask & mask) != 0UL)
                kind = BitStatusKind.Variable;
            else
                kind = BitStatusKind.AlwaysClear;

            statuses[bit] = new BitStatusViewModel(bit, kind);
        }

        return statuses;
    }

    private static LowByteBucketViewModel[] CreateLowByteHeatmap(ReadOnlySpan<int> counts, int valueCount)
    {
        int maxCount = 0;
        for (int i = 0; i < counts.Length; i++)
            maxCount = Math.Max(maxCount, counts[i]);

        LowByteBucketViewModel[] buckets = new LowByteBucketViewModel[counts.Length];

        for (int i = 0; i < counts.Length; i++)
        {
            int count = counts[i];
            double ratio = maxCount == 0 ? 0.0d : count / (double)maxCount;
            double share = count / (double)valueCount;
            string hex = i.ToInvariant("X2");
            double intensity = count == 0 ? 0.0d : Math.Max(0.12d, ratio);
            string formattedCount = count.ToInvariant("N0");
            string formattedShare = share.ToInvariant("P1");

            buckets[i] = new LowByteBucketViewModel(i, hex,
                formattedCount,
                formattedShare,
                intensity,
                $"0x{hex}: {formattedCount} / {valueCount.ToInvariant("N0")} unique values ({formattedShare})");
        }

        return buckets;
    }

    private static BitDistributionBucketViewModel[] CreateBitDistribution<T>(IntAnalysisReport<T> analysis) => CreateBitBuckets(analysis.Bits.SetBitCounts.Span, analysis.Values.Count, analysis.GetValueBitEntropy);

    // Gaps are tracked as 64-bit values, but a gap between two sorted values always fits in the value type's width.
    private static BitDistributionBucketViewModel[] CreateDeltaBitDistribution<T>(IntAnalysisReport<T> analysis)
    {
        ReadOnlySpan<int> counts = analysis.Gaps.DeltaBitCounts.Span;
        return CreateBitBuckets(counts[..Math.Min(counts.Length, analysis.Bits.BitWidth)], analysis.Gaps.Count, analysis.GetDeltaBitEntropy);
    }

    private static PopcountBucketViewModel[] CreatePopcountDistribution(ReadOnlySpan<int> counts, int valueCount)
    {
        PopcountBucketViewModel[] buckets = new PopcountBucketViewModel[counts.Length];

        for (int i = 0; i < counts.Length; i++)
            buckets[i] = new PopcountBucketViewModel(i, counts[i], valueCount);

        return buckets;
    }

    private static BitDistributionBucketViewModel[] CreateBitBuckets(ReadOnlySpan<int> counts, int totalCount, Func<int, double> getEntropy)
    {
        BitDistributionBucketViewModel[] buckets = new BitDistributionBucketViewModel[counts.Length];

        for (int bit = 0; bit < counts.Length; bit++)
            buckets[bit] = new BitDistributionBucketViewModel(bit, counts[bit], totalCount, getEntropy(bit));

        return buckets;
    }

    private static string FormatBitMask(ulong value, int bitWidth)
    {
        int digitCount = Math.Clamp((bitWidth + 3) / 4, 1, 16);
        return "0x" + value.ToString($"X{digitCount}", CultureInfo.InvariantCulture);
    }
}