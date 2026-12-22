using System.Globalization;
using System.Numerics;
using Genbox.FastData.Analyzer.UI.Features.Distribution;
using Genbox.FastData.Analyzer.UI.Presentation.Statistics;
using Genbox.FastData.Library.Analysis.Data;
using Genbox.FastData.Library.Analysis.Stats;

namespace Genbox.FastData.Analyzer.UI.Tests.Features.Distribution;

public class AnalyzerDistributionBuilderTests
{
    [Fact]
    public void CreateDisplayData_EqualRangeHandlesFullUInt64Domain()
    {
        ulong[] values = [ulong.MinValue, ulong.MaxValue];

        DistributionDisplayData displayData = CreateIntegerDisplayData(values,
            new DistributionDisplayOptions(3));

        Assert.Collection(displayData.Buckets,
            bucket => AssertBucket(bucket, "0 - 6,148,914,691,236,517,205", 1),
            bucket => AssertBucket(bucket, "6,148,914,691,236,517,206 - 12,297,829,382,473,034,410", 0),
            bucket => AssertBucket(bucket, "12,297,829,382,473,034,411 - 18,446,744,073,709,551,615", 1));

        Assert.Equal("0 - 6.15E+18", displayData.Buckets[0].Range);
    }

    [Fact]
    public void CreateDisplayData_LowerBoundCountsMatchPerValueFormula()
    {
        int[] requestedBucketCounts = [1, 2, 3, 7, 16, 127, 1024, 2048];
        long[] signedExtremes = [long.MinValue, long.MinValue, long.MinValue + 1, -1, 0, 1, long.MaxValue - 1, long.MaxValue, long.MaxValue];
        ulong[] unsignedExtremes = [ulong.MinValue, ulong.MinValue, 1, 2, ulong.MaxValue / 2, ulong.MaxValue - 1, ulong.MaxValue, ulong.MaxValue];
        short[] duplicates = [-10, -10, -10, -9, -1, -1, 0, 0, 0, 1, 9, 10, 10, 10];
        int[] constant = [42, 42, 42, 42, 42];
        Random random = new Random(0x5eed);
        int[] randomValues = new int[10_000];

        for (int i = 0; i < randomValues.Length; i++)
            randomValues[i] = random.Next(-1_000_000, 1_000_001);

        Array.Sort(randomValues);

        AssertIntegerDistributionMatchesPerValueFormula(signedExtremes, requestedBucketCounts);
        AssertIntegerDistributionMatchesPerValueFormula(unsignedExtremes, requestedBucketCounts);
        AssertIntegerDistributionMatchesPerValueFormula(duplicates, requestedBucketCounts);
        AssertIntegerDistributionMatchesPerValueFormula(constant, requestedBucketCounts);
        AssertIntegerDistributionMatchesPerValueFormula(randomValues, requestedBucketCounts);
    }

    [Fact]
    public void CreateStringDisplayData_PreservesSparseWeightsBalanceAndFirstPeak()
    {
        StringLengthStats lengths = new StringLengthStats(1,
            9,
            24,
            5,
            new[] { new StringLengthFrequency(1, 2), new StringLengthFrequency(4, 1), new StringLengthFrequency(9, 2) });

        DistributionDisplayData displayData = AnalyzerDistributionBuilder.CreateStringDisplayData(lengths,
            new DistributionDisplayOptions(3, TestContext.Current.CancellationToken));

        Assert.Equal([2, 1, 2], displayData.Buckets.Select(static bucket => bucket.CountValue));
        SummaryStatViewModel peak = Assert.Single(displayData.Stats, static stat => stat.Name == "Peak");
        SummaryStatViewModel balance = Assert.Single(displayData.Stats, static stat => stat.Name == "Balance");
        Assert.Equal("2", peak.Value);
        Assert.Equal("Bucket 1: 1 - 3", peak.Detail);
        Assert.Equal("96.0 %", balance.Value);
    }

    [Fact]
    public void Select_AutomaticCountUsesRiceRuleAndCaps()
    {
        AssertAutomaticSelection(0, UInt128.Zero, 0);
        AssertAutomaticSelection(1, UInt128.One, 1);
        AssertAutomaticSelection(2, UInt128.CreateChecked(100), 2);
        AssertAutomaticSelection(8, UInt128.CreateChecked(100), 4);
        AssertAutomaticSelection(27, UInt128.CreateChecked(100), 6);
        AssertAutomaticSelection(28, UInt128.CreateChecked(100), 7);
        AssertAutomaticSelection(100, UInt128.CreateChecked(2), 2);
        AssertAutomaticSelection(262_144, UInt128.CreateChecked(1_000_000), 128);
        AssertAutomaticSelection(262_145, UInt128.CreateChecked(1_000_000), 128);
        AssertAutomaticSelection(int.MaxValue, UInt128.CreateChecked(ulong.MaxValue), 128);
    }

    [Fact]
    public void Select_ManualCountPreservesRequestSubjectToManualAndDomainLimits()
    {
        DistributionBucketCountSelection sparseSelection = DistributionBucketCountSelector.Select(16, 2, UInt128.CreateChecked(1_000_001));
        DistributionBucketCountSelection maximumSelection = DistributionBucketCountSelector.Select(5_000, 2_000, UInt128.CreateChecked(10_000));
        DistributionBucketCountSelection tinyDomainSelection = DistributionBucketCountSelector.Select(16, 100, UInt128.CreateChecked(2));

        Assert.Equal(new DistributionBucketCountSelection(16, 16), sparseSelection);
        Assert.Equal(new DistributionBucketCountSelection(5_000, 1024), maximumSelection);
        Assert.Equal(new DistributionBucketCountSelection(16, 2), tinyDomainSelection);
    }

    private static void AssertAutomaticSelection(int plottedValueCount, UInt128 domainCardinality, int expectedBucketCount)
    {
        DistributionBucketCountSelection selection = DistributionBucketCountSelector.Select(null, plottedValueCount, domainCardinality);

        Assert.Null(selection.RequestedBucketCount);
        Assert.Equal(expectedBucketCount, selection.EffectiveBucketCount);
    }

    private static void AssertIntegerDistributionMatchesPerValueFormula<T>(T[] sortedValues, int[] requestedBucketCounts)
        where T : struct, IBinaryInteger<T>, IFormattable
    {
        T[] uniqueValues = sortedValues.Distinct().ToArray();
        BigInteger minimum = BigInteger.CreateChecked(uniqueValues[0]);
        BigInteger domainSize = (BigInteger.CreateChecked(uniqueValues[^1]) - minimum) + 1;

        foreach (int requestedBucketCount in requestedBucketCounts)
        {
            DistributionDisplayData displayData = CreateIntegerDisplayData(sortedValues, new DistributionDisplayOptions(requestedBucketCount));
            int bucketCount = displayData.Buckets.Count;
            int[] counts = new int[bucketCount];

            foreach (T value in uniqueValues)
                counts[(int)(((BigInteger.CreateChecked(value) - minimum) * bucketCount) / domainSize)]++;

            for (int i = 0; i < bucketCount; i++)
            {
                BigInteger start = minimum + ((((domainSize * i) + bucketCount) - 1) / bucketCount);
                BigInteger end = (minimum + ((((domainSize * (i + 1)) + bucketCount) - 1) / bucketCount)) - 1;
                ValueDistributionBucketViewModel bucket = displayData.Buckets[i];
                AssertBucket(bucket, string.Create(CultureInfo.InvariantCulture, $"{start:N0} - {end:N0}"), counts[i]);
                Assert.Equal(counts[i] / (double)uniqueValues.Length, bucket.Share);
            }
        }
    }

    private static DistributionDisplayData CreateIntegerDisplayData<T>(IReadOnlyList<T> values, DistributionDisplayOptions options)
        where T : struct, IBinaryInteger<T>, IFormattable
    {
        PreparedDataset<T> prepared = DatasetPreparer.Prepare(values.ToArray(), token: options.Token);
        return AnalyzerDistributionBuilder.CreateIntegerDisplayData(prepared.UniqueValues, options);
    }

    /// <summary>Checks the exact bucket boundaries, which large ranges keep in the tooltip while showing a short form.</summary>
    private static void AssertBucket(ValueDistributionBucketViewModel bucket, string range, int count)
    {
        Assert.Equal(range, bucket.EffectiveRangeToolTip);
        Assert.Equal(count, bucket.CountValue);
    }
}