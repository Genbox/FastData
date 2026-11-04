using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// Length(inputKey) > Value;
/// <summary>Rejects strings whose length is greater than the configured maximum.</summary>
/// <param name="Value">The inclusive maximum accepted length.</param>
public sealed record LengthGreaterThanEarlyExit(int Value) : IEarlyExit
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => Ir.Greater(context.Length(), Ir.I32(Value));

    /// <inheritdoc />
    public ulong KeyspaceSize => (ulong)(int.MaxValue - Value);

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => (other is LengthOutOfRangeEarlyExit range && Value >= range.Max)
                                                          || (other is LengthGreaterThanEarlyExit otherExit && Value > otherExit.Value)
                                                          || (other is LengthNotEqualEarlyExit exact && Value == exact.Value);
}