using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// return Length(inputKey) != value;
/// <summary>Rejects strings whose length differs from the required length.</summary>
/// <param name="Value">The only accepted string length.</param>
public sealed record LengthNotEqualEarlyExit(int Value) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => Ir.NotEqual(context.Length(), Ir.I32(Value));

    /// <inheritdoc />
    public ulong KeyspaceSize => 1;

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;
}