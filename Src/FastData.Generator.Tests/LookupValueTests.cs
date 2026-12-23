using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Library.Ir.Model;
using static Genbox.FastData.Library.Ir.Building.IrFactory;
using static Genbox.FastData.Library.Ir.TestSupport.IrTestPrograms;

namespace Genbox.FastData.Generator.Tests;

public class LookupValueTests
{
    [Fact]
    public void ValueType_ArrayStorage_ReturnsElementType()
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.I32);
        IrDataId values = builder.Program.AddData("values", builder.Program.Text.PackStrings(["seven"]));
        builder.Values = new LookupValues(values);
        FastDataProgram lookup = builder.Build(Block(Return(Constant(-1))));

        Assert.Equal(IrType.String, lookup.ValueType);
    }

    [Fact]
    public void ValueType_MembershipOnlyLookup_ReturnsNull()
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.I32);
        FastDataProgram lookup = builder.Build(Block(Return(Constant(-1))));

        Assert.Null(lookup.ValueType);
    }

    [Fact]
    public void ValueType_RecordStorage_ReturnsFieldType()
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.I32);
        IrRecordId entry = builder.Program.DeclareRecord("Entry");
        IrFieldId field = builder.Program.AddField(entry, "value", IrType.String);
        IrDataId values = builder.Program.AddData("values", new IrArrayLiteral(IrType.Record(entry), [new IrRecordLiteral(entry, [Constant("seven")])]));
        builder.Values = new LookupValues(values, field);
        FastDataProgram lookup = builder.Build(Block(Return(Constant(-1))));

        Assert.Equal(IrType.String, lookup.ValueType);
    }
}