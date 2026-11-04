using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

/// <summary>
/// Rejects strings whose character at the given offset falls strictly inside a missing interior range: values in
/// <c>(Min, Max)</c> exclusive were never observed, using a single unsigned subtraction check.
/// </summary>
/// <remarks>Since the unit read returns <see cref="uint" />, the subtraction is naturally unsigned and no cast is needed.</remarks>
/// <param name="Min">The exclusive lower bound of the rejected range.</param>
/// <param name="Max">The exclusive upper bound of the rejected range.</param>
/// <param name="Offset">The start-relative index, or a negative end-relative index.</param>

// UnitAt(inputKey, Offset) > Min && UnitAt(inputKey, Offset) < Max;
public sealed record UnitAtInRangeEarlyExit(char Min, char Max, int Offset = 0) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => KeyspaceSize == 0 ? Ir.Bool(false) : Ir.LessOrEqual(Ir.Subtract(context.UnitAt(Offset, false), Ir.U32((uint)(Min + 1))), Ir.U32(unchecked((uint)(Max - Min - 2))));

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other)
    {
        if (other is not UnitAtInRangeEarlyExit otherExit || Offset != otherExit.Offset)
            return false;

        if (Min == otherExit.Min && Max == otherExit.Max)
            return false;

        return Min >= otherExit.Min && Max <= otherExit.Max;
    }

    /// <inheritdoc />
    public ulong KeyspaceSize
    {
        get
        {
            ulong diff = (ulong)(Max - Min);
            return diff > 1 ? diff - 1 : 0;
        }
    }
}