using System.Numerics;
using Genbox.FastData.Library.Analysis.Data;

namespace Genbox.FastData.Library.Analysis.Tests.Data;

public class RadixSorterTests
{
    private const int Length = RadixSorter.MinimumLength + 1000;

    [Fact]
    public void TrySort_MatchesArraySortForEveryIntegerType()
    {
        AssertIntegersMatchArraySort<sbyte>();
        AssertIntegersMatchArraySort<byte>();
        AssertIntegersMatchArraySort<short>();
        AssertIntegersMatchArraySort<ushort>();
        AssertIntegersMatchArraySort<int>();
        AssertIntegersMatchArraySort<uint>();
        AssertIntegersMatchArraySort<long>();
        AssertIntegersMatchArraySort<ulong>();
    }

    [Fact]
    public void TrySort_MatchesArraySortForFloatingPointTypes()
    {
        AssertFloatsMatchArraySort<float>();
        AssertFloatsMatchArraySort<double>();
    }

    [Fact]
    public void TrySort_PlacesNegativeZeroBeforePositiveZero()
    {
        double[] values = new double[Length];

        for (int i = 0; i < values.Length; i++)
        {
            values[i] = (i % 4) switch
            {
                0 => 0.0d,
                1 => -0.0d,
                2 => -i,
                _ => i
            };
        }

        Assert.True(RadixSorter.TrySort(values, TestContext.Current.CancellationToken));

        double[] expected = (double[])values.Clone();
        Array.Sort(expected);
        Assert.Equal(expected, values); // xUnit compares doubles numerically, so -0 equals 0 here.

        bool[] zeroIsNegative = values.Where(value => value == 0.0d).Select(double.IsNegative).ToArray();
        Assert.Equal(zeroIsNegative.OrderDescending().ToArray(), zeroIsNegative);
    }

    private static void AssertIntegersMatchArraySort<T>() where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
    {
        Random random = new Random(42);

        // Full-range keys exercise every byte; a narrow range repeats values and leaves high bytes constant so passes are skipped.
        T[] fullRange = Enumerable.Range(0, Length).Select(_ => T.CreateTruncating(random.NextInt64())).ToArray();
        T[] narrowRange = Enumerable.Range(0, Length).Select(_ => T.CreateTruncating(random.Next(-50, 50))).ToArray();
        T[] constant = Enumerable.Repeat(T.CreateTruncating(7), Length).ToArray();
        T[] extremes = Enumerable.Range(0, Length).Select(i => (i % 3) switch
        {
            0 => T.MinValue,
            1 => T.MaxValue,
            _ => T.Zero
        }).ToArray();

        T[] presorted = fullRange.Order().ToArray();

        foreach (T[] values in new[] { fullRange, narrowRange, constant, extremes, presorted })
            AssertMatchesArraySort(values);
    }

    private static void AssertFloatsMatchArraySort<T>() where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Random random = new Random(42);

        // Mixed signs and magnitudes, repeated values, and the finite extremes and subnormals at both ends of the range.
        T[] mixed = Enumerable.Range(0, Length).Select(_ => T.CreateChecked((random.NextDouble() - 0.5d) * Math.Pow(10, random.Next(-30, 30)))).ToArray();
        T[] repeated = Enumerable.Range(0, Length).Select(_ => T.CreateChecked(random.Next(-20, 20) * 0.25d)).ToArray();
        T[] extremes = Enumerable.Range(0, Length).Select(i => (i % 5) switch
        {
            0 => T.MaxValue,
            1 => T.MinValue,
            2 => T.Epsilon,
            3 => -T.Epsilon,
            _ => T.One
        }).ToArray();

        T[] presorted = mixed.Order().ToArray();

        foreach (T[] values in new[] { mixed, repeated, extremes, presorted })
            AssertMatchesArraySort(values);
    }

    private static void AssertMatchesArraySort<T>(T[] values)
    {
        T[] expected = (T[])values.Clone();
        Array.Sort(expected);

        Assert.True(RadixSorter.TrySort(values, TestContext.Current.CancellationToken));
        Assert.Equal(expected, values);
    }
}