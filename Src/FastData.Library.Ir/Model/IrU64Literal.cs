using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Model;

public sealed record IrU64Literal(ulong Value) : IrLiteral
{
    public override IrType Type => IrType.U64;
}