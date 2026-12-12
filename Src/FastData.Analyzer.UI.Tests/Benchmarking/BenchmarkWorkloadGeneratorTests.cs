using System.Buffers;
using System.Text;
using Genbox.FastData.Analyzer.UI.Benchmarking;
using Genbox.FastData.Library.Import.Enums;

namespace Genbox.FastData.Analyzer.UI.Tests.Benchmarking;

public class BenchmarkWorkloadGeneratorTests
{
    [Theory]
    [InlineData(nameof(BenchmarkWorkloadKind.Missing), 64)]
    [InlineData(nameof(BenchmarkWorkloadKind.Mixed), 32)]
    public void IntegerMisses_BalanceInteriorHolesAndExteriorValues(string workloadName, int missCount)
    {
        BenchmarkDataset dataset = new BenchmarkDataset(TypeCode.Int32, new[] { 100, 200, 300 });
        BenchmarkWorkloadKind kind = Enum.Parse<BenchmarkWorkloadKind>(workloadName, false);
        GeneratedBenchmarkWorkload result = BenchmarkWorkloadGenerator.Generate(dataset, new BenchmarkWorkloadSpec(kind, 64, Seed: 123), TestContext.Current.CancellationToken);

        int[] queries = Assert.IsType<int[]>(result.Queries);
        int[] misses = queries.Where((_, index) => !result.ExpectedHits[index]).ToArray();
        Assert.Equal(missCount, misses.Length);
        Assert.Equal(missCount / 2, misses.Count(static value => value > 100 && value < 300));
        Assert.All(misses, static value => Assert.False(value is 100 or 200 or 300));
    }

    [Fact]
    public void IntegerMisses_UseOnlyExteriorValuesForDenseObservedRange()
    {
        BenchmarkDataset dataset = new BenchmarkDataset(TypeCode.Int32, new[] { 100, 101, 102 });
        GeneratedBenchmarkWorkload result = BenchmarkWorkloadGenerator.Generate(dataset, new BenchmarkWorkloadSpec(BenchmarkWorkloadKind.Missing, 64), TestContext.Current.CancellationToken);

        Assert.All(Assert.IsType<int[]>(result.Queries), static value => Assert.True(value < 100 || value > 102));
    }

    [Fact]
    public void Random_UsesObservedDomainAndReportsActualHits()
    {
        BenchmarkDataset dataset = new BenchmarkDataset(TypeCode.Int32, new[] { 1, 3 });

        GeneratedBenchmarkWorkload result = BenchmarkWorkloadGenerator.Generate(dataset, new BenchmarkWorkloadSpec(BenchmarkWorkloadKind.Random, 257, Seed: 456), TestContext.Current.CancellationToken);

        int[] queries = Assert.IsType<int[]>(result.Queries);
        Assert.All(queries, value => Assert.InRange(value, 1, 3));
        int actualHits = queries.Count(static value => value is 1 or 3);
        Assert.Equal(actualHits, result.HitCount);
        Assert.Equal(queries.Select(static value => value is 1 or 3), result.ExpectedHits);
    }

    [Theory]
    [InlineData(nameof(BenchmarkWorkloadKind.Mixed))]
    [InlineData(nameof(BenchmarkWorkloadKind.Random))]
    public void SampledWorkload_WithoutCountUsesProtocolDefault(string workloadName)
    {
        BenchmarkDataset dataset = CreateInt32Dataset();
        BenchmarkWorkloadKind kind = Enum.Parse<BenchmarkWorkloadKind>(workloadName, false);

        GeneratedBenchmarkWorkload result = BenchmarkWorkloadGenerator.Generate(dataset, new BenchmarkWorkloadSpec(kind, Seed: 123), TestContext.Current.CancellationToken);

        Assert.Equal(BenchmarkLimits.DefaultQueryCount, result.Queries!.Length);
    }

    [Fact]
    public void Generation_WithSameSeedIsDeterministic()
    {
        BenchmarkDataset dataset = CreateInt32Dataset();
        BenchmarkWorkloadSpec spec = new BenchmarkWorkloadSpec(BenchmarkWorkloadKind.Mixed, 101, 0.4, 987_654_321);

        GeneratedBenchmarkWorkload first = BenchmarkWorkloadGenerator.Generate(dataset, spec, TestContext.Current.CancellationToken);
        GeneratedBenchmarkWorkload second = BenchmarkWorkloadGenerator.Generate(dataset, spec, TestContext.Current.CancellationToken);

        Assert.Equal(Assert.IsType<int[]>(first.Queries), Assert.IsType<int[]>(second.Queries));
        Assert.Equal(first.ExpectedHits, second.ExpectedHits);
    }

    [Fact]
    public void RandomStrings_PreserveValidUtf16Scalars()
    {
        BenchmarkDataset dataset = new BenchmarkDataset(TypeCode.String, new[] { "aðŸ˜€", "Î²ðŸš€z" });

        GeneratedBenchmarkWorkload random = BenchmarkWorkloadGenerator.Generate(dataset, new BenchmarkWorkloadSpec(BenchmarkWorkloadKind.Random, 128, Seed: 42), TestContext.Current.CancellationToken);

        Assert.All(Assert.IsType<string[]>(random.Queries), static value =>
        {
            ReadOnlySpan<char> remaining = value;

            while (!remaining.IsEmpty)
            {
                OperationStatus status = Rune.DecodeFromUtf16(remaining, out _, out int consumed);
                Assert.Equal(OperationStatus.Done, status);
                remaining = remaining[consumed..];
            }
        });
    }

    [Fact]
    public void EveryWorkload_SupportsEveryConcreteStorageTypeAndMarksHitsCorrectly()
    {
        BenchmarkDataset[] datasets =
        [
            new BenchmarkDataset(TypeCode.SByte, new sbyte[] { -1, 1 }),
            new BenchmarkDataset(TypeCode.Byte, new byte[] { 1, 255 }),
            new BenchmarkDataset(TypeCode.Int16, new short[] { -2, 2 }),
            new BenchmarkDataset(TypeCode.UInt16, new ushort[] { 2, 65535 }),
            new BenchmarkDataset(TypeCode.Int32, new[] { -3, 3 }),
            new BenchmarkDataset(TypeCode.UInt32, new uint[] { 3, 4294967295 }),
            new BenchmarkDataset(TypeCode.Int64, new long[] { -4, 4 }),
            new BenchmarkDataset(TypeCode.UInt64, new ulong[] { 4, 18446744073709551615 }),
            new BenchmarkDataset(TypeCode.Single, new[] { -1.5f, 1.5f }),
            new BenchmarkDataset(TypeCode.Double, new[] { -2.5, 2.5 }),
            new BenchmarkDataset(TypeCode.String, new[] { "alpha", "beta" })
        ];

        foreach (BenchmarkDataset dataset in datasets)
        {
            foreach (BenchmarkWorkloadKind kind in Enum.GetValues<BenchmarkWorkloadKind>())
            {
                GeneratedBenchmarkWorkload result = BenchmarkWorkloadGenerator.Generate(dataset, new BenchmarkWorkloadSpec(kind, 8, Seed: 123), TestContext.Current.CancellationToken);
                Assert.True(result.UnavailableReason == null, dataset.DataType.ToString());
                AssertExpectedHitsMatchMembership(dataset, result);
                Assert.Equal(kind == BenchmarkWorkloadKind.Existing ? dataset.Keys.Length : 8, result.Queries!.Length);

                switch (kind)
                {
                    case BenchmarkWorkloadKind.Existing:
                        Assert.Equal(dataset.Keys.Cast<object>().Order(), result.Queries.Cast<object>().Order());
                        Assert.Equal(dataset.Keys.Length, result.HitCount);
                        break;
                    case BenchmarkWorkloadKind.Missing:
                        Assert.Equal(0, result.HitCount);
                        break;
                    case BenchmarkWorkloadKind.Mixed:
                        Assert.Equal(4, result.HitCount);
                        break;
                }
            }
        }
    }

    private static void AssertExpectedHitsMatchMembership(BenchmarkDataset dataset, GeneratedBenchmarkWorkload workload)
    {
        for (int i = 0; i < workload.Queries!.Length; i++)
            Assert.Equal(Array.IndexOf(dataset.Keys, workload.Queries.GetValue(i)) >= 0, workload.ExpectedHits[i]);
    }

    private static BenchmarkDataset CreateInt32Dataset() => new BenchmarkDataset(TypeCode.Int32, new[] { 1, 3, 5 });
}