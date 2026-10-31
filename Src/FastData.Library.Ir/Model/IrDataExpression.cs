using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Model;

/// <summary>Reads an immutable data declaration.</summary>
public sealed class IrDataExpression(IrDataId dataId) : IrExpression
{
    public IrDataId DataId { get; } = dataId;
    public IrType Type => DataId.Type;
}