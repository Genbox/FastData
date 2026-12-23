using Genbox.FastData.Generators.StringHash;
using Genbox.FastData.Generators.StringHash.Framework;
using Genbox.FastData.Library.Ir.Model;

namespace Genbox.FastData.Tests;

public sealed class StringHashProgramTests
{
    [Fact]
    public void GetProgram_AssociationTableChangedAfterwards_KeepsOwnCopy()
    {
        int[] values = Enumerable.Range(0, 256).ToArray();
        GPerfStringHash hash = new GPerfStringHash(values, new int[1], [0], 1, false);
        HashProgram program = hash.GetProgram();
        StringHashFunc function = program.Compile();
        values[42] = 99;

        Assert.Equal(42UL, function([42], 1));
        IrData data = Assert.Single(program.Data);
        Assert.Equal("AssociationValues", data.Name);
        Assert.Equal(42, Assert.IsType<IrPackedArrayLiteral<int>>(data.Value).Values[42]);
    }
}