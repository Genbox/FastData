using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// !IsAsciiOnly(inputKey);
/// <summary>Rejects strings that contain one or more non-ASCII characters.</summary>
public sealed record IsAsciiOnlyEarlyExit : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => Ir.Not(context.IsAscii());

    /// <inheritdoc />
    public ulong KeyspaceSize => ulong.MaxValue;

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;
}