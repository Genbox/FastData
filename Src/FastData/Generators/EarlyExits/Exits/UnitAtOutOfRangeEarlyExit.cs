using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

/// <summary>
/// Rejects strings whose character at the given offset falls outside the observed [Min, Max] range using a single
/// unsigned subtraction check: <c>UnitAt(key, offset) - Min &gt; Max - Min</c>.
/// </summary>
/// <remarks>Since the unit read returns <see cref="uint" />, the subtraction is naturally unsigned and no cast is needed.</remarks>
/// <param name="Min">The inclusive minimum accepted unit value.</param>
/// <param name="Max">The inclusive maximum accepted unit value.</param>
/// <param name="Offset">The start-relative index, or a negative end-relative index.</param>
public sealed record UnitAtOutOfRangeEarlyExit(char Min, char Max, int Offset = 0) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => Ir.Greater(Ir.Subtract(context.UnitAt(Offset, false), Ir.U32(Min)), Ir.U32(unchecked((uint)(Max - Min))));

    /// <inheritdoc />
    public ulong KeyspaceSize => Min + (ulong)(char.MaxValue - Max);

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;
}