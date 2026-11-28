using Genbox.FastData.Library.Ir.Model;

namespace Genbox.FastData.Library.Ir.Optimization;

/// <summary>Execution facts and resource limits for generic IR optimization.</summary>
public sealed class IrOptimizerOptions
{
    internal bool FuseAdjacentReturns { get; init; }
    internal bool RotateBitmapIndexes { get; init; }
    internal IrFunctionId? BitmapTrailingZeroCount { get; init; }
    internal IrSerialHashReadBuiltins? SerialHashReads { get; init; }
    internal bool XorUnitBitmap { get; init; }
    internal IrShortAsciiPrefixBuiltins? ShortAsciiPrefixBuiltins { get; init; }
    internal (IrFunctionId Lookup, IrFunctionId Hash)? FixedLengthHash { get; init; }
    internal (IrFunctionId Function, bool MembershipOnly)? ConditionalLookup { get; init; }
    internal IrPackedStringScan.Bindings? PackedStringScan { get; init; }
    internal bool BoundedBitmapMasks { get; init; }

    /// <summary>Describes external functions. Unspecified functions are treated as unknown; defined functions are analyzed from their bodies.</summary>
    public Func<IrFunctionId, IrFunctionEffects>? FunctionEffects { get; init; }

    /// <summary>Maximum distinct Boolean atoms considered by algebraic minimization. Larger expressions still receive local reductions and balancing.</summary>
    public int BooleanAtomLimit { get; init; } = 12;

    /// <summary>Maximum decision nodes allocated for one Boolean minimization.</summary>
    public int BooleanNodeLimit { get; init; } = 1024;
}