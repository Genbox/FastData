using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// UnitAt(inputKey, Offset) < Value;
/// <summary>Rejects strings whose unit at a fixed offset is less than the configured minimum.</summary>
/// <param name="Value">The inclusive minimum accepted unit value.</param>
/// <param name="Offset">The start-relative index, or a negative end-relative index.</param>
public sealed record UnitAtLessThanEarlyExit(char Value, int Offset = 0) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => Ir.Less(context.UnitAt(Offset, false), Ir.U32(Value));

    /// <inheritdoc />
    public ulong KeyspaceSize => Value;

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => (other is UnitAtOutOfRangeEarlyExit range && Offset == range.Offset && Value <= range.Min) || (other is UnitAtLessThanEarlyExit otherExit && Offset == otherExit.Offset && Value < otherExit.Value);
}