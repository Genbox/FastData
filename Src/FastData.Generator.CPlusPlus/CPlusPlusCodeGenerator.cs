using Genbox.FastData.Generator.CPlusPlus.Internal;
using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Prepared;

namespace Genbox.FastData.Generator.CPlusPlus;

public sealed class CPlusPlusCodeGenerator(CodeGeneratorConfig config) : CodeGenerator(config)
{
    public override IrBuiltinOperation SupportedBuiltins => IrBuiltins.Required | IrBuiltinOperation.TrailingZeroCount;

    protected override SourceEmitter CreateEmitter(PreparedLookup lookup) => new CPlusPlusEmitter(Config, new EmissionContext(lookup));
}