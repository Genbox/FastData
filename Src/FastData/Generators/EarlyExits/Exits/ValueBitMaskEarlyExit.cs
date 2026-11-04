using System.Numerics;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// (inputKey & Mask) != 0;
/// <summary>Rejects integral keys that have any configured forbidden bit set.</summary>
/// <param name="Mask">The mask of bits that cannot be set in an accepted key.</param>
public sealed record ValueBitMaskEarlyExit(ulong Mask) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => EarlyExitIr.BitMask(context.Key, Mask);

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;

    /// <inheritdoc />
    public ulong KeyspaceSize => (ulong)BitOperations.PopCount(Mask);
}