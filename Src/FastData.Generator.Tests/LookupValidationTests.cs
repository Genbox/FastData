using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Library.Ir.Building;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Enums;
using Genbox.FastData.Library.Ir.Validation;
using static Genbox.FastData.Library.Ir.Building.IrFactory;
using static Genbox.FastData.Library.Ir.TestSupport.IrTestPrograms;

namespace Genbox.FastData.Generator.Tests;

/// <summary>One rejected example per lookup contract rule.</summary>
public class LookupValidationTests
{
    [Fact]
    public void Validate_BuiltinWithWrongSignature_ThrowsTypeMismatch()
    {
        IrExternalFunction wrong = new IrExternalFunction(IrBuiltins.GetSymbol(IrBuiltinOperation.TextLength), new IrFunctionSignature(IrType.Bool, [IrType.String]));
        Assert.Equal(IrDiagnosticCode.TypeMismatch, Assert.Throws<IrValidationException>(() => IrBuiltins.Validate(new IrProgram([wrong]))).Code);
    }

    [Fact]
    public void Build_FoldFunctionWithDifferentReturnType_ThrowsInvalidContract()
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.String, IrTextEncoding.Utf8, x =>
        {
            IrFunctionBuilder function = x.Function("Wrong", IrType.U16);
            function.Parameter("unit", IrType.U8);
            function.Define(Block(Return(new IrU16Literal(0))));
            return function.Id;
        });

        IrBlock body = Block(Return(Constant(-1)));
        Assert.Equal(IrDiagnosticCode.InvalidContract, Assert.Throws<IrValidationException>(() => builder.Build(body)).Code);
    }

    [Fact]
    public void Validate_UnrecognizedSymbol_AcceptsExternalFunction()
    {
        IrExternalFunction external = new IrExternalFunction("fastdata.lookup.unknown", new IrFunctionSignature(IrType.I32, []));
        IrBuiltins.Validate(new IrProgram([external]));
    }

    [Fact]
    public void Build_ValueEnumerationWithoutValueStorage_ThrowsInvalidContract()
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.I32);
        IrFunctionBuilder next = builder.Program.Function("Next", IrType.I64);
        next.Parameter("position", IrType.I64);
        next.Define(Block(Return(Constant(-1L))));
        IrFunctionBuilder element = builder.Program.Function("Element", IrType.I32);
        element.Parameter("position", IrType.I64);
        element.Define(Block(Return(Constant(0))));
        builder.Enumeration = new LookupEnumeration(next.Id, element.Id, element.Id);
        Assert.Equal(IrDiagnosticCode.InvalidContract, Assert.Throws<IrValidationException>(() => builder.Build(Block(Return(Constant(-1))))).Code);
    }

    [Fact]
    public void Build_ValueFieldFromOtherRecord_ThrowsInvalidContract()
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.I32);
        IrRecordId stored = builder.Program.DeclareRecord("Stored");
        builder.Program.AddField(stored, "value", IrType.I32);
        IrRecordId other = builder.Program.DeclareRecord("Other");
        IrFieldId field = builder.Program.AddField(other, "value", IrType.I32);
        IrDataId values = builder.Program.AddData("values", new IrArrayLiteral(IrType.Record(stored), [new IrRecordLiteral(stored, [Constant(42)])]));
        builder.Values = new LookupValues(values, field);
        IrBlock body = Block(Return(Constant(0)));
        Assert.Equal(IrDiagnosticCode.InvalidContract, Assert.Throws<IrValidationException>(() => builder.Build(body)).Code);
    }
}