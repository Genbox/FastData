using Genbox.FastData.Config;
using Genbox.FastData.Enums;
using Genbox.FastData.Generators.Contexts;
using Genbox.FastData.Internal;
using Genbox.FastData.Internal.Analysis;
using Genbox.FastData.Internal.Structures;

namespace Genbox.FastData.Tests;

public class BitSetStructureTests
{
    private static readonly string[] _contiguousStringValues = ["zero", "one", "two"];
    private static readonly int[] _contiguousIntValues = [100, 110, 120];
    private static readonly int[] _sparseIntValues = [10, 20, 0, 40];
    private static readonly int[] _wideSparseIntValues = [10, 0, 0, 0, 0, 0, 0, 0, 20];

    [Fact]
    public void DenseValues_ContiguousZeroBased_UsesNoOccupancy()
    {
        ReadOnlyMemory<int> keys = (int[])[0, 1, 2];
        ReadOnlyMemory<string> values = (string[])["zero", "one", "two"];

        BitSetStructure<int, string> structure = new BitSetStructure<int, string>(KeyAnalyzer.GetNumericProperties(keys, token: TestContext.Current.CancellationToken));
        BitSetContext<string>? context = structure.Create(keys, values);

        Assert.NotNull(context);
        Assert.False(context.HasOccupancy);
        Assert.Empty(context.BitSet);
        Assert.Equal(_contiguousStringValues, context.Values.ToArray());
    }

    [Fact]
    public void DenseValues_OffsetContiguous_UsesNoOccupancy()
    {
        ReadOnlyMemory<int> keys = (int[])[10, 11, 12];
        ReadOnlyMemory<int> values = (int[])[100, 110, 120];

        BitSetStructure<int, int> structure = new BitSetStructure<int, int>(KeyAnalyzer.GetNumericProperties(keys, token: TestContext.Current.CancellationToken));
        BitSetContext<int>? context = structure.Create(keys, values);

        Assert.NotNull(context);
        Assert.False(context.HasOccupancy);
        Assert.Empty(context.BitSet);
        Assert.Equal(_contiguousIntValues, context.Values.ToArray());
    }

    [Fact]
    public void DenseValues_SparseDense_UsesOccupancyAndLeavesMissingValuesDefault()
    {
        ReadOnlyMemory<int> keys = (int[])[0, 1, 3];
        ReadOnlyMemory<int> values = (int[])[10, 20, 40];

        BitSetStructure<int, int> structure = new BitSetStructure<int, int>(KeyAnalyzer.GetNumericProperties(keys, token: TestContext.Current.CancellationToken));
        BitSetContext<int>? context = structure.Create(keys, values);

        Assert.NotNull(context);
        Assert.True(context.HasOccupancy);
        Assert.Equal(0b1011UL, context.BitSet[0]);
        Assert.Equal(_sparseIntValues, context.Values.ToArray());
    }

    [Fact]
    public void DenseValues_DensityLimitFallback_UsesConditionalWhenRangeFactorRejected()
    {
        ReadOnlyMemory<int> keys = (int[])[0, 1, 10];

        NumericStructures<int, int> structures = new NumericStructures<int, int>(keys, KeyAnalyzer.GetNumericProperties(keys, token: TestContext.Current.CancellationToken), new NumericDataConfig(),
            static _ => throw new InvalidOperationException("Hash data should not be needed."));

        Assert.Equal(StructureType.Conditional, structures.GetBest(true, StructureConfig.Default).Type);
    }

    [Fact]
    public void HandlesUInt64ValuesAboveInt64Max()
    {
        ReadOnlyMemory<ulong> keys = (ulong[])[9_223_372_036_854_775_804UL, 9_223_372_036_854_775_812UL];
        ReadOnlyMemory<int> values = (int[])[10, 20];

        BitSetStructure<ulong, int> structure = new BitSetStructure<ulong, int>(KeyAnalyzer.GetNumericProperties(keys, token: TestContext.Current.CancellationToken));
        BitSetContext<int>? context = structure.Create(keys, values);

        Assert.NotNull(context);
        Assert.Equal(0b1_0000_0001UL, context.BitSet[0]);
        Assert.Equal(_wideSparseIntValues, context.Values.ToArray());
    }
}