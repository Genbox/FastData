using System.Numerics;
using Genbox.FastData.Library.Analysis.Analysis;
using Genbox.FastData.Library.Analysis.Analysis.Accumulators;
using Genbox.FastData.Library.Analysis.Analysis.Helpers;
using Genbox.FastData.Library.Analysis.Analysis.Stats;

namespace Genbox.FastData.Library.Analysis.Tests.Accumulators;

public class IntDistributionStatsAccumulatorTests
{
    [Fact]
    public void Complete_MatchesExactDivisionForEverySmallSortedSequence()
    {
        for (int totalRange = 1; totalRange <= 10; totalRange++)
        {
            int valueCount = totalRange + 1;
            int requiredOffsets = 1 | (1 << totalRange);

            for (int offsetMask = 0; offsetMask < 1 << valueCount; offsetMask++)
            {
                if ((offsetMask & requiredOffsets) != requiredOffsets)
                    continue;

                int totalCount = BitOperations.PopCount((uint)offsetMask);
                int[] expectedFrequencies = new int[totalCount];
                IntDistributionStatsAccumulator accumulator = new IntDistributionStatsAccumulator(totalCount, (ulong)totalRange);
                UInt128 domainCardinality = UInt128.CreateChecked(totalRange) + UInt128.One;

                for (int offset = 0; offset <= totalRange; offset++)
                {
                    if ((offsetMask & (1 << offset)) == 0)
                        continue;

                    accumulator.Update((ulong)offset, 0.0d, 0.0d);
                    UInt128 numerator = UInt128.CreateChecked(offset) * UInt128.CreateChecked(totalCount);
                    int bucketIndex = int.CreateChecked(numerator / domainCardinality);
                    expectedFrequencies[bucketIndex]++;
                }

                IntDistributionStats stats = accumulator.Complete();
                double expectedEntropy = MathHelper.CalculateEntropy(expectedFrequencies, totalCount);
                double expectedNormalizedEntropy = MathHelper.NormalizeEntropy(expectedEntropy, totalCount);
                Assert.Equal(expectedEntropy, stats.Entropy);
                Assert.Equal(expectedNormalizedEntropy, stats.NormalizedEntropy);
            }
        }
    }

    [Fact]
    public void Complete_ComputesUniformSpatialEvidence()
    {
        const int valueCount = 256;
        IntDistributionStatsAccumulator accumulator = new IntDistributionStatsAccumulator(AnalysisConstants.DefaultDistributionBucketCount, valueCount - 1);

        for (int i = 0; i < valueCount; i++)
        {
            double normalizedValue = i / (valueCount - 1.0d);
            accumulator.Update((ulong)i, normalizedValue, normalizedValue);
        }

        IntDistributionStats stats = accumulator.Complete();
        Assert.Equal(0.0d, stats.MaximumQuantileDeviation);
        Assert.InRange(stats.OccupancyDispersion, 0.0d, 2.0d);
    }
}