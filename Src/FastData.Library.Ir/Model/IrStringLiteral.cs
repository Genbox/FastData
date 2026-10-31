using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Model;

public sealed record IrStringLiteral(string Value) : IrLiteral
{
    public string Value { get; } = Value;
    public override IrType Type => IrType.String;
}