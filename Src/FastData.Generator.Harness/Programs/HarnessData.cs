using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generator.Harness.Programs;

internal sealed class HarnessData(string name, IrType type) : IrExtensionExpression
{
    public string Name { get; } = name;
    public IrType Type { get; } = type;
    public IReadOnlyList<IrExpression> Children => [];
}