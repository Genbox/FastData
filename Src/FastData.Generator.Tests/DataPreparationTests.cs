using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using static Genbox.FastData.Library.Ir.TestSupport.IrTestPrograms;

namespace Genbox.FastData.Generator.Tests;

public class DataPreparationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Create_ExportedLiteralReusedByData_ReferencesPrivateDeclaration(bool text)
    {
        IrLiteral literal = text ? Constant(new string('x', 5000)) : new IrRecordLiteral(new IrRecordId(0), [Constant(7)]);
        PreparedData exported = new PreparedData("Default", literal, true);
        PreparedData storage = new PreparedData("fdData0", text ? literal : new IrRecordLiteral(new IrRecordId(1), [literal]));

        PreparedEmissionPlan plan = PreparedEmissionPlan.Create([exported, storage], []);

        string? name = plan.Reference(literal);
        Assert.NotEqual("Default", name);
        Assert.Contains(plan.Data, data => data.Name == name && !data.Exported);
    }
}