using System.Collections.Generic;
using Genbox.FastData.Library.Ir.Model;
using Genbox.FastData.Library.Ir.Model.Abstracts;

namespace Genbox.FastData.Library.Ir.Execution;

/// <summary>Executes an external call with its identity in the program's callable table.</summary>
/// <remarks>Handlers obey the same runtime contract as <see cref="IrExternalHandler" />. Distinct slots remain distinct even when they share a declaration object.</remarks>
/// <param name="id">The callable slot being invoked.</param>
/// <param name="function">The declaration stored in that slot.</param>
/// <param name="arguments">Already-evaluated values in parameter order.</param>
/// <returns>The literal returned by the external implementation.</returns>
public delegate IrLiteral IrExternalSlotHandler(IrFunctionId id, IrExternalFunction function, IReadOnlyList<IrLiteral> arguments);