using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// Length(inputKey) < Value;
/// <summary>Rejects strings whose length is less than the configured minimum.</summary>
/// <param name="Value">The inclusive minimum accepted length.</param>
public sealed record LengthLessThanEarlyExit(int Value) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => Ir.Less(context.Length(), Ir.I32(Value));

    /// <inheritdoc />
    public ulong KeyspaceSize => (ulong)Value;

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => (other is LengthOutOfRangeEarlyExit range && Value <= range.Min) || (other is LengthLessThanEarlyExit otherExit && Value < otherExit.Value) || (other is LengthNotEqualEarlyExit exact && Value == exact.Value);
}