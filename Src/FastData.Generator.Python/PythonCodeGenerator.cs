using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Generator.Python.Internal;

namespace Genbox.FastData.Generator.Python;

public sealed class PythonCodeGenerator(CodeGeneratorConfig config, PythonVariant variant = PythonVariant.Python) : CodeGenerator(config)
{
    public override IrBuiltinOperation SupportedBuiltins => PythonText.SupportedBuiltins(Encoding);

    protected override SourceEmitter CreateEmitter(PreparedLookup lookup) => new PythonEmitter(Config, variant, new EmissionContext(lookup));
}