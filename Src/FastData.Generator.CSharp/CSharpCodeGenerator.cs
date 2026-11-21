using Genbox.FastData.Generator.CSharp.Internal;
using Genbox.FastData.Generator.Emission;
using Genbox.FastData.Generator.Operations;
using Genbox.FastData.Generator.Prepared;
using Genbox.FastData.Library.Ir.Model;

namespace Genbox.FastData.Generator.CSharp;

public sealed class CSharpCodeGenerator(CSharpCodeGeneratorConfig config) : CodeGenerator(config)
{
    public override IrBuiltinOperation SupportedBuiltins => IrBuiltins.All;

    protected override SourceEmitter CreateEmitter(PreparedLookup lookup) => new CSharpEmitter((CSharpCodeGeneratorConfig)Config, new EmissionContext(lookup));

    protected override bool InlineArrayElements(IrArrayLiteral array, IReadOnlyList<PreparedRecord> records)
    {
        const int MinSetterArrayLength = 512;
        return array is { Count: >= MinSetterArrayLength, ElementType.RecordId: {} recordId } && records[recordId.Value].IsInline && array.Elements.All(static element => element is IrRecordLiteral);
    }
}