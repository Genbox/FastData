using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Generator.Rust.Internal;

namespace Genbox.FastData.Generator.Rust;

public sealed class RustCodeGenerator(CodeGeneratorConfig config) : CodeGenerator(config)
{
    public override IrBuiltinOperation SupportedBuiltins => RustText.SupportedBuiltins(Encoding);

    protected override SourceEmitter CreateEmitter(PreparedLookup lookup) => new RustEmitter(Config, new EmissionContext(lookup));
}