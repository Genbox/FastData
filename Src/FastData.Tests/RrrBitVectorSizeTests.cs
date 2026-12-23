using System.Globalization;
using System.Text;
using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Internal.Structures;
using Genbox.FastData.Library.Testing.Helpers;
using Genbox.FastData.Library.Testing.TestClasses;

namespace Genbox.FastData.Tests;

/// <summary>Records the emitted size of dense and sparse RRR bit vectors and raw masks next to Elias-Fano and a plain bit set, in bits per key.</summary>
/// <remarks>
/// The expected table is the evidence behind the layout choice in Docs/Architecture/DataStructures.md. It changes when an
/// encoding changes size. The row's last column is the layout <see cref="RrrBitVectorStructure{TKey,TValue}" /> emits.
/// </remarks>
public class RrrBitVectorSizeTests
{
    private const int Count = 20000;

    private const string Expected = """
                                    shape                                 density    dense   sparse    masks  s.masks  Elias-Fano  bit set  emitted
                                    spread 0.1%                            0.0010   404.17   118.17  1066.63    47.69       12.44   999.97  sparse masks
                                    spread 1%                              0.0100    44.12    46.86   106.65    44.82        8.96    99.99  dense
                                    spread 1/64                            0.0156    29.69    33.34    68.26    43.17        8.50    64.00  dense
                                    spread 10%                             0.1000     7.54     8.21    10.67    16.85        5.57    10.00  dense
                                    spread 25%                             0.2500     4.14     4.40     4.27     8.43        4.50     4.00  dense
                                    spread 50%                             0.5000     2.52     2.59     2.13     4.27        3.50     2.00  dense masks
                                    spread 90%                             0.9000     0.94     0.98     1.19     2.37        2.39     1.11  dense
                                    runs 50-200, gaps 50-200               0.5243     0.98     1.04     2.03     2.37        3.39     1.91  dense
                                    runs 100-1000, gaps 100-1000           0.5364     0.85     0.75     1.99     2.18        3.33     1.87  sparse
                                    runs 100-1000, gaps 1000-10000         0.1037     3.44     0.78    10.28     2.19        5.51     9.64  sparse
                                    runs 16-64, gaps 1000-5000             0.0136    25.17     3.40    78.46     4.29        8.44    73.56  sparse
                                    runs 500-2000, gaps 1-3                0.9984     0.50     0.53     1.07     2.14        2.25     1.00  dense
                                    natural sparse (1000 keys)             0.0370    16.72    14.02    28.83    25.31        7.62    27.07  sparse
                                    """;
    private static readonly string[] Layouts = ["dense", "sparse", "dense masks", "sparse masks"];

    [Fact]
    public void Analyze_SpreadAndClusteredKeys_SelectsEliasFanoOrRrr()
    {
        NumericDataConfig config = new NumericDataConfig();
        int[] spread = Enumerable.Range(0, 7680).Select(static i => i * 1000).ToArray();
        int[] denseDirectory = Enumerable.Range(0, 7680).Select(static i => i * 65).ToArray();
        int[] runs = Enumerable.Range(0, 7680).Select(static i => ((i / 60) * 6000) + (i % 60)).ToArray();

        Assert.Equal(StructureType.EliasFano, FastDataGenerator.Analyze(spread, config).Structure);
        Assert.Equal(StructureType.RrrBitVector, FastDataGenerator.Analyze(denseDirectory, config).Structure);
        Assert.Equal(StructureType.RrrBitVector, FastDataGenerator.Analyze(runs, config).Structure);
    }

    [Fact]
    public void GetOverheadBytes_DataShapes_MatchesSmallestLayoutAndSizeTable()
    {
        StringBuilder table = new StringBuilder();
        table.Append(CultureInfo.InvariantCulture, $"{"shape",-36}{"density",9}{"dense",9}{"sparse",9}{"masks",9}{"s.masks",9}{"Elias-Fano",12}{"bit set",9}  emitted");

        foreach ((string shape, int[] keys) in Shapes())
        {
            long range = (long)keys[^1] - keys[0];
            long[] layouts = RrrBitVectorStructureTests.MeasureLayouts(keys, true);
            RrrBitVectorContext context = new RrrBitVectorStructure<int, byte>(keys).Create(keys, ReadOnlyMemory<byte>.Empty);
            int emitted = (context.UsesMasks ? 2 : 0) + (context.IsSparse ? 1 : 0);
            Assert.Equal(layouts[emitted], context.GetOverheadBytes());
            Assert.Equal(layouts.Min(), context.GetOverheadBytes());

            long eliasFano = new EliasFanoStructure<int, byte>(keys[0], keys[^1], StructureSettings.Default.EliasFanoSkipQuantum).GetInfo(keys).OverheadBytes;
            long bitSet = ((range / 64) + 1) * sizeof(ulong);

            table.Append('\n');
            table.Append(CultureInfo.InvariantCulture, $"{shape,-36}{keys.Length / (range + 1d),9:F4}");
            table.Append(CultureInfo.InvariantCulture, $"{Bits(layouts[0]),9:F2}{Bits(layouts[1]),9:F2}{Bits(layouts[2]),9:F2}{Bits(layouts[3]),9:F2}{Bits(eliasFano),12:F2}{Bits(bitSet),9:F2}  {Layouts[emitted]}");

            double Bits(long bytes) => (bytes * 8d) / keys.Length;
        }

        string actual = table.ToString();
        Assert.True(string.Equals(Expected.ReplaceLineEndings("\n"), actual, StringComparison.Ordinal), actual);
    }

    private static IEnumerable<(string Shape, int[] Keys)> Shapes()
    {
        yield return ("spread 0.1%", RrrTestData.Uniform(Count, 0.001));
        yield return ("spread 1%", RrrTestData.Uniform(Count, 0.01));
        yield return ("spread 1/64", RrrTestData.Uniform(Count, 1 / 64d));
        yield return ("spread 10%", RrrTestData.Uniform(Count, 0.10));
        yield return ("spread 25%", RrrTestData.Uniform(Count, 0.25));
        yield return ("spread 50%", RrrTestData.Uniform(Count, 0.50));
        yield return ("spread 90%", RrrTestData.Uniform(Count, 0.90));
        yield return ("runs 50-200, gaps 50-200", RrrTestData.Clustered(Count, 50, 200, 50, 200));
        yield return ("runs 100-1000, gaps 100-1000", RrrTestData.Clustered(Count, 100, 1000, 100, 1000));
        yield return ("runs 100-1000, gaps 1000-10000", RrrTestData.Clustered(Count, 100, 1000, 1000, 10000));
        yield return ("runs 16-64, gaps 1000-5000", RrrTestData.Clustered(Count, 16, 64, 1000, 5000));
        yield return ("runs 500-2000, gaps 1-3", RrrTestData.Clustered(Count, 500, 2000, 1, 3));

        // The harness's own sparse vector: steps of 7 to 17 with larger jumps every 31 and 127 keys.
        TestVector<int> natural = TestVectorHelper.GetValueTestVectors().OfType<TestVector<int>>().First(static vector => vector.StructureType == StructureType.RrrBitVector && vector.Identifier.EndsWith("_natural_sparse", StringComparison.Ordinal));
        yield return ("natural sparse (1000 keys)", natural.Keys);
    }
}