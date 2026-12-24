using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Generator.Rust.Internal;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generator.Rust;

public sealed class RustCodeGenerator(CodeGeneratorConfig config) : CodeGenerator(config)
{
    public override IrBuiltinOperation SupportedBuiltins => RustText.SupportedBuiltins(Encoding);

    protected override SourceEmitter CreateEmitter(PreparedLookup lookup)
    {
        EmissionContext context = new EmissionContext(lookup);
        Dictionary<string, IrLiteral> statics = context.Plan.Data
                                                       .Where(static data => data is { Exported: false, Value: IrArrayLiteralBase or IrRecordLiteral or IrStringLiteral })
                                                       .ToDictionary(static data => data.Name, static data => data.Value, StringComparer.Ordinal);

        return new RustEmitter(Config, context, statics);
    }
}