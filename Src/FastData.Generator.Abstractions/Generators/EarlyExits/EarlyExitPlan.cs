using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.EarlyExits;

/// <summary>Ordered IR predicates and their optimization settings.</summary>
public sealed class EarlyExitPlan
{
    /// <summary>Captures predicates in execution order.</summary>
    /// <remarks>The caller transfers ownership of the exits array and must not mutate it.</remarks>
    public EarlyExitPlan(IEarlyExit[] exits, bool optimize = true)
    {
        ArgumentNullException.ThrowIfNull(exits);
        Exits = exits;
        Optimize = optimize;
    }

    /// <summary>Gets predicates in execution order.</summary>
    public IReadOnlyList<IEarlyExit> Exits { get; }

    /// <summary>Gets whether predicate simplification is enabled.</summary>
    public bool Optimize { get; }

    internal IrExpression GetCondition(IEarlyExit exit, IEarlyExitIrContext context)
    {
        IrExpression condition = exit.GetCondition(context);
        return Optimize ? EarlyExitOptimizer.Visit(condition) : condition;
    }
}