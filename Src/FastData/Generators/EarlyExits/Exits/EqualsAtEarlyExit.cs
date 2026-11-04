using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// A negative offset means "ends with" so target-specific string units cannot change the suffix position.
// !EqualsAt(inputKey, offset, fragment);
/// <summary>Rejects strings whose segment at a fixed offset does not equal the required fragment.</summary>
/// <param name="Fragment">The fragment that must match.</param>
/// <param name="Offset">The zero-based start offset; any negative value selects a suffix comparison.</param>
/// <param name="IgnoreCase">Whether to compare ASCII letters without regard to case.</param>
public sealed record EqualsAtEarlyExit(string Fragment, int Offset, bool IgnoreCase) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => Ir.Not(context.EqualsAt(Fragment, Offset, IgnoreCase));

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;

    /// <inheritdoc />
    public ulong KeyspaceSize => (ulong)Fragment.Length;
}