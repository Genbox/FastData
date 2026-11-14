using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

/// <summary>
/// Rejects strings whose length falls outside the observed [Min, Max] range using a single unsigned subtraction check:
/// <c>(uint)(Length(key) - Min) &gt; (uint)(Max - Min)</c>.
/// </summary>
/// <param name="Min">The inclusive minimum accepted length.</param>
/// <param name="Max">The inclusive maximum accepted length.</param>
public sealed record LengthOutOfRangeEarlyExit(int Min, int Max) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => Ir.Greater(Ir.Convert(IrType.U32, EarlyExitIr.SignedSubtract(context.Length(), Ir.I32(Min))), Ir.U32(unchecked((uint)(Max - Min))));

    /// <inheritdoc />
    public ulong KeyspaceSize => (ulong)Min + (ulong)(int.MaxValue - Max);

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;
}