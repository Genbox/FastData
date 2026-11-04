using System.Numerics;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// inputKey >= Start && inputKey <= End && ((MissingBitSet & (1UL << (inputKey - Start))) != 0);
/// <summary>Rejects integral keys that are marked missing within a bounded 64-value window.</summary>
/// <typeparam name="T">The integral key type.</typeparam>
/// <param name="Start">The inclusive value represented by bit zero.</param>
/// <param name="End">The inclusive upper bound of the bitmap window.</param>
/// <param name="MissingBitSet">The bitmap whose set bits identify rejected values.</param>
public sealed record ValueBitSetEarlyExit<T>(T Start, T End, ulong MissingBitSet) : IEarlyExit where T : INumber<T>, IMinMaxValue<T>
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => EarlyExitIr.ValueBitmap(context.Key, ulong.CreateTruncating(Start), ulong.CreateTruncating(End), MissingBitSet);

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;

    /// <inheritdoc />
    public ulong KeyspaceSize => (ulong)BitOperations.PopCount(MissingBitSet);
}