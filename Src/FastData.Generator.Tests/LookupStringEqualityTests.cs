using Genbox.FastData.Generator.Building;
using Genbox.FastData.Generator.Execution;
using Genbox.FastData.Generator.Model;
using Genbox.FastData.Generator.Tests.Code;
using Genbox.FastData.Library.Ir.Execution;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model.Enums;
using static Genbox.FastData.Library.Ir.Building.IrFactory;
using static Genbox.FastData.Library.Ir.TestSupport.IrTestPrograms;

namespace Genbox.FastData.Generator.Tests;

public class LookupStringEqualityTests
{
    [Theory]
    [InlineData('@', '@')]
    [InlineData('A', 'a')]
    [InlineData('Z', 'z')]
    [InlineData('[', '[')]
    [InlineData('`', '`')]
    [InlineData('a', 'a')]
    [InlineData('{', '{')]
    public void AsciiFold_CodeUnit_LowersOnlyUppercaseLetters(char unit, char expected)
    {
        static IrLiteral Fold(IrLiteral value, IrTextEncoding encoding) => LookupTestPrograms.Evaluate(IrType.String, value.Type, x => Call(x.Keys.FoldFunctionId!.Value, value), encoding, LookupText.CreateAsciiFold);

        Assert.Equal(new IrU8Literal((byte)expected), Fold(new IrU8Literal((byte)unit), IrTextEncoding.Utf8));
        Assert.Equal(new IrU16Literal(expected), Fold(new IrU16Literal(unit), IrTextEncoding.Utf16));
    }

    [Theory]
    [InlineData(IrTextEncoding.Utf8, false)]
    [InlineData(IrTextEncoding.Utf16, false)]
    [InlineData(IrTextEncoding.Utf8, true)]
    [InlineData(IrTextEncoding.Utf16, true)]
    public void Find_OrdinalOrAsciiFoldedKeys_MatchesOnlyEqualKeys(IrTextEncoding encoding, bool fold)
    {
        FastDataProgramBuilder builder = new FastDataProgramBuilder(IrType.String, encoding, fold ? LookupText.CreateAsciiFold : null);
        IrBlock body = Block(ReturnIf(builder.Keys.Equal(Read(builder.KeyParameterId), Constant("éA")), Constant(0), Constant(-1)));
        FastDataProgram lookup = builder.Build(body);
        IrInterpreter interpreter = new IrInterpreter(lookup.Program, IrBuiltinEvaluator.CreateHandler(lookup.Program));

        Assert.Equal(Constant(0), interpreter.Invoke(lookup.Contract.FindFunctionId, Constant("éA")));
        Assert.Equal(Constant(fold ? 0 : -1), interpreter.Invoke(lookup.Contract.FindFunctionId, Constant("éa")));
        Assert.Equal(Constant(-1), interpreter.Invoke(lookup.Contract.FindFunctionId, Constant("ÉA")));
        Assert.Equal(Constant(-1), interpreter.Invoke(lookup.Contract.FindFunctionId, Constant("")));
        Assert.Equal(Constant(-1), interpreter.Invoke(lookup.Contract.FindFunctionId, Constant("é")));
        Assert.Equal(Constant(-1), interpreter.Invoke(lookup.Contract.FindFunctionId, Constant("éAa")));
    }
}