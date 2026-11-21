using Genbox.FastData.Config;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Internal;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

/// <summary>Rejects keys whose computed hash is outside the observed hash range.</summary>
/// <param name="Min">The inclusive minimum hash.</param>
/// <param name="Max">The inclusive maximum hash.</param>
public sealed record HashOutOfRangeEarlyExit(ulong Min, ulong Max) : IEarlyExit
{
    bool IEarlyExit.RequiresHash => true;

    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => EarlyExitIr.OutsideRange(context.Hash, Min, Max);

    /// <inheritdoc />
    public ulong KeyspaceSize => ulong.MaxValue - (Max - Min);

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;

    internal double RejectionRatio => Math.ScaleB((double)KeyspaceSize, -64);

    internal static HashOutOfRangeEarlyExit? CreateCandidate(HashData? hashData, EarlyExitConfig config)
    {
        if (hashData == null || !config.IsEarlyExitEnabled(typeof(HashOutOfRangeEarlyExit)))
            return null;

        HashOutOfRangeEarlyExit candidate = new HashOutOfRangeEarlyExit(hashData.MinHashCode, hashData.MaxHashCode);
        return candidate.KeyspaceSize == 0 ? null : candidate;
    }
}