using System.Numerics;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// (BitSet & (1UL << (int)((Length(inputKey) - 1) & 63))) == 0UL;
/// <summary>Rejects strings whose length is absent from the configured length bitmap.</summary>
/// <param name="BitSet">The bitmap of accepted lengths from 1 through 64.</param>
public sealed record LengthBitmapEarlyExit(ulong BitSet) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => EarlyExitIr.LengthBitmap(context.Length(), BitSet);

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;

    /// <inheritdoc />
    public ulong KeyspaceSize
    {
        get
        {
            // Bitmap tracks observed lengths in the first 64 slots; rejected count is missing bits.
            int observed = BitOperations.PopCount(BitSet);
            return 64UL - (ulong)observed;
        }
    }
}