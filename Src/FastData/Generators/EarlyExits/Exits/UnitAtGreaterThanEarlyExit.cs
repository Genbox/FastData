using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// UnitAt(inputKey, Offset) > Value;
/// <summary>Rejects strings whose unit at a fixed offset is greater than the configured maximum.</summary>
/// <param name="Value">The inclusive maximum accepted unit value.</param>
/// <param name="Offset">The start-relative index, or a negative end-relative index.</param>
public sealed record UnitAtGreaterThanEarlyExit(char Value, int Offset = 0) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => Ir.Greater(context.UnitAt(Offset, false), Ir.U32(Value));

    /// <inheritdoc />
    public ulong KeyspaceSize => (ulong)(char.MaxValue - Value);

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => (other is UnitAtOutOfRangeEarlyExit range && Offset == range.Offset && Value >= range.Max) || (other is UnitAtGreaterThanEarlyExit otherExit && Offset == otherExit.Offset && Value > otherExit.Value);
}