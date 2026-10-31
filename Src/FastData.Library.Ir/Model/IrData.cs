using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Model;

/// <summary>Named immutable program data. Its identity is its position in <see cref="IrProgram.Data" />.</summary>
public sealed class IrData(string name, IrLiteral value)
{
    public string Name { get; } = name ?? throw Fail("A declaration name is required.");
    public IrLiteral Value { get; } = value;

    public IrType Type => Value.Type;
}