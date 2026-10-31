using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Model;

public sealed record IrU8Literal(byte Value) : IrLiteral
{
    public override IrType Type => IrType.U8;
}