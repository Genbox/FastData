using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Model;

public sealed record IrI16Literal(short Value) : IrLiteral
{
    public override IrType Type => IrType.I16;
}