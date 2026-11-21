using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generator.Prepared;

/// <summary>An immutable named data value.</summary>
public sealed class PreparedData(string name, IrLiteral value, bool exported = false)
{
    public bool Exported { get; } = exported;
    public string Name { get; } = name;
    public IrLiteral Value { get; } = value;
    public IrType Type => Value.Type;

    /// <summary>Whether the initializer inlines the array elements.</summary>
    public bool InlineElements { get; internal init; }
}