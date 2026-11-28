using Genbox.FastData.Library.Ir.Model;

namespace Genbox.FastData.Library.Ir.Optimization;

/// <summary>Execution facts and resource limits for generic IR optimization.</summary>
public sealed class IrOptimizerOptions
{
    internal IrSerialHashReadBuiltins? SerialHashReads { get; init; }

    /// <summary>Describes external functions. Unspecified functions are treated as unknown; defined functions are analyzed from their bodies.</summary>
    public Func<IrFunctionId, IrFunctionEffects>? FunctionEffects { get; init; }

    /// <summary>Maximum distinct Boolean atoms considered by algebraic minimization. Larger expressions still receive local reductions and balancing.</summary>
    public int BooleanAtomLimit { get; init; } = 12;

    /// <summary>Maximum decision nodes allocated for one Boolean minimization.</summary>
    public int BooleanNodeLimit { get; init; } = 1024;
}