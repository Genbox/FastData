using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// inputKey != Value;
/// <summary>Rejects keys that differ from the required value.</summary>
/// <typeparam name="T">The key type.</typeparam>
/// <param name="Value">The only accepted value.</param>
public sealed record ValueNotEqualEarlyExit<T>(T Value) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => Ir.NotEqual(context.Key, EarlyExitIr.Constant(Value!, context.Key.Type));

    /// <inheritdoc />
    public ulong KeyspaceSize => 1;

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => false;
}