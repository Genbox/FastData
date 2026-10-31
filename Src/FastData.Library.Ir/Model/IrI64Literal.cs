using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Model;

public sealed record IrI64Literal(long Value) : IrLiteral
{
    public override IrType Type => IrType.I64;
}