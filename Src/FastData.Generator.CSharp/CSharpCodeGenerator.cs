using Genbox.FastData.Generator.CSharp.Internal;
using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Prepared;

namespace Genbox.FastData.Generator.CSharp;

public sealed class CSharpCodeGenerator(CSharpCodeGeneratorConfig config) : CodeGenerator(config)
{
    public override IrBuiltinOperation SupportedBuiltins => IrBuiltins.All;

    protected override SourceEmitter CreateEmitter(PreparedLookup lookup) => new CSharpEmitter((CSharpCodeGeneratorConfig)Config, new EmissionContext(lookup));
}