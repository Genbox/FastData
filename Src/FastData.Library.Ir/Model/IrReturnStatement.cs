using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Model;

public sealed class IrReturnStatement(IrExpression value) : IrStatement
{
    public IrExpression Value { get; } = value;
}