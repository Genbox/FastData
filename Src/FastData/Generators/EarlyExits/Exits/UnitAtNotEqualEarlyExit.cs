using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// UnitAt(inputKey, Offset) != Value;
/// <summary>Rejects strings whose unit at a fixed offset differs from the required value.</summary>
/// <param name="Value">The only accepted normalized unit value.</param>
/// <param name="IgnoreCase">Whether to normalize ASCII letters to lowercase.</param>
/// <param name="Offset">The start-relative index, or a negative end-relative index.</param>
public sealed record UnitAtNotEqualEarlyExit(char Value, bool IgnoreCase, int Offset = 0) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => Ir.NotEqual(context.UnitAt(Offset, IgnoreCase), Ir.U32(Value));

    /// <inheritdoc />
    public ulong KeyspaceSize => 1;

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;
}