using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Genbox.FastData.Library.Ir.Model;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// Length(inputKey) > Min && Length(inputKey) < Max;
/// <summary>Rejects strings whose length falls strictly inside an unobserved range.</summary>
/// <param name="Min">The exclusive lower bound of the rejected range.</param>
/// <param name="Max">The exclusive upper bound of the rejected range.</param>
public sealed record LengthInRangeEarlyExit(int Min, int Max) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => KeyspaceSize == 0 ? Ir.Bool(false) : Ir.LessOrEqual(Ir.Convert(IrType.U32, EarlyExitIr.SignedSubtract(context.Length(), Ir.I32(Min + 1))), Ir.U32(unchecked((uint)(Max - Min - 2))));

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other)
    {
        if (other is not LengthInRangeEarlyExit otherExit)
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