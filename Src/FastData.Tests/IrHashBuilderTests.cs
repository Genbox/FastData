using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Internal.Analysis.Hashing;
using Genbox.FastData.Internal.Enums;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using ArraySegment = Genbox.FastData.Internal.Misc.ArraySegment;
using HashIr = Genbox.FastData.Internal.Analysis.Hashing.HashIr;

namespace Genbox.FastData.Tests;

public class IrHashBuilderTests
{
    [Fact]
    public void Build_RightAlignedSegmentReadsFromEndOfInput()
    {
        StringHashFunc func = IrHashBuilder.Build(new ArraySegment(0, 1, Alignment.Right), static (_, read) => HashIr.Convert(read, IrType.U64), static hash => hash).Compile();

        Assert.Equal(func([1, 2], 2), func([9, 2], 2));
        Assert.NotEqual(func([1, 2], 2), func([1, 9], 2));
    }

    [Fact]
    public void Build_FullTailUsesInitialSeedForEmptyInput()
    {
        const ulong seed = 17UL;
        StringHashFunc func = IrHashBuilder.Build(new ArraySegment(0, -1, Alignment.Left), MixExpression, static hash => hash, initialSeed: seed).Compile();

        Assert.Equal(seed, func([], 0));
    }

    [Fact]
    public void Build_FullTailProcessesLargeInputsThroughParallelLanes()
    {
        const int startOffset = 3;
        const ulong seed = 17UL;
        byte[] data = new byte[45];

        for (int i = 0; i < data.Length; i++)
            data[i] = (byte)(i + 1);

        StringHashFunc func = IrHashBuilder.Build(new ArraySegment(startOffset, -1, Alignment.Left), MixExpression, static hash => hash, initialSeed: seed).Compile();

        Assert.Equal(15424232090363977065ul, func(data, data.Length));
    }

    private static IrExpression MixExpression(IrExpression hash, IrExpression read) => IrFactory.Add(IrFactory.Multiply(hash, HashIr.Constant(131UL)), read);
}