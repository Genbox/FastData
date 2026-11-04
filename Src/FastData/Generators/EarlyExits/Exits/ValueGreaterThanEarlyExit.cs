using System.Numerics;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Internal;
using Genbox.FastData.Library.Ir.Model.Abstracts;
using Ir = Genbox.FastData.Library.Ir.Building.IrFactory;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// inputKey > Value;
/// <summary>Rejects keys that are greater than the configured maximum.</summary>
/// <typeparam name="T">The key type.</typeparam>
/// <param name="Value">The inclusive maximum accepted value.</param>
public sealed record ValueGreaterThanEarlyExit<T>(T Value) : IEarlyExit where T : INumber<T>, IMinMaxValue<T>
{
    IrExpression IEarlyExit.GetCondition(IEarlyExitIrContext context) => Ir.Greater(context.Key, EarlyExitIr.Constant(Value, context.Key.Type));

    /// <inheritdoc />
    public ulong KeyspaceSize => NumericType<T>.IsInteger
        ? unchecked(ulong.CreateTruncating(T.MaxValue) - ulong.CreateTruncating(Value))
        : ulong.CreateSaturating(double.CreateChecked(T.MaxValue) - double.CreateChecked(Value));

    /// <inheritdoc />
    public bool IsWorseThan(IEarlyExit other) => (other is ValueOutOfRangeEarlyExit<T> range && Value >= range.Max) || (other is NaNOrOutOfRangeEarlyExit<T> guard && Value >= guard.Maximum) || (other is ValueGreaterThanEarlyExit<T> otherExit && Value > otherExit.Value);
}