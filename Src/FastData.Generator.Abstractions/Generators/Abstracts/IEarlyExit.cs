using Genbox.FastData.Generators.EarlyExits;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Generators.Abstracts;

/// <summary>Defines the interface for early exit strategies used by code generators.</summary>
public interface IEarlyExit
{
    /// <summary>Gets a heuristic size of the keyspace this early exit rejects.</summary>
    /// <remarks>Callers divide it by the observed span of the inspected property to estimate a rejection ratio. It is not an exact count of rejected keys.</remarks>
    ulong KeyspaceSize { get; }

    /// <summary>Gets whether the condition reads <see cref="IEarlyExitIrContext.Hash" />.</summary>
    bool RequiresHash => false;

    /// <summary>Constructs the IR condition that rejects a key.</summary>
    IrExpression GetCondition(IEarlyExitIrContext context);

    /// <summary>An optional emission-only predicate for the same key, using the values already prepared by GetCondition.</summary>
    internal virtual IrExpression? GetEmissionCondition(IEarlyExitIrContext context) => null;

    /// <summary>Determines whether this early exit is less useful than another candidate.</summary>
    /// <param name="other">The candidate to compare with.</param>
    /// <returns><see langword="true" /> when <paramref name="other" /> should be preferred.</returns>
    bool IsWorseThan(IEarlyExit other);
}