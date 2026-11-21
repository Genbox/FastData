using System.Numerics;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// (BitSet & (1UL << (int)((Length(inputKey) - 1) & 63))) == 0UL;
/// <summary>Rejects strings whose length is absent from the configured length bitmap.</summary>
/// <param name="BitSet">The bitmap of accepted length residues, indexed by (length minus one) modulo 64.</param>
public sealed record LengthBitmapEarlyExit(ulong BitSet) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => EarlyExitIr.LengthBitmap(context.Length(), BitSet);

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;

    /// <inheritdoc />
    public ulong KeyspaceSize => 64UL - (ulong)BitOperations.PopCount(BitSet);

    internal long GetRejectedCount(int minLength, long span)
    {
        ulong missing = ~BitSet;
        long rejected = (span / 64) * BitOperations.PopCount(missing);
        int tailLength = (int)(span % 64);

        if (tailLength == 0)
            return rejected;

        ulong tail = BitOperations.RotateRight(missing, (minLength - 1) & 63);
        return rejected + BitOperations.PopCount(tail & (ulong.MaxValue >> (64 - tailLength)));
    }
}