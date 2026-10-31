using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Model;

public sealed record IrBoolLiteral(bool Value) : IrLiteral
{
    public override IrType Type => IrType.Bool;
}