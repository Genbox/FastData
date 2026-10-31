using System.Linq.Expressions;
using System.Numerics;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits.Abstracts;
using Genbox.FastData.Internal;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// inputKey > Value;
/// <summary>Rejects keys that are greater than the configured maximum.</summary>
/// <typeparam name="T">The key type.</typeparam>
/// <param name="Value">The inclusive maximum accepted value.</param>
public sealed record ValueGreaterThanEarlyExit<T>(T Value) : ValueComparisonEarlyExitBase<T>(Value) where T : INumber<T>, IMinMaxValue<T>
{
    /// <inheritdoc />
    public override ulong KeyspaceSize => NumericType<T>.IsInteger
        ? unchecked(ulong.CreateTruncating(T.MaxValue) - ulong.CreateTruncating(Value))
        : ulong.CreateSaturating(double.CreateChecked(T.MaxValue) - double.CreateChecked(Value));

    /// <inheritdoc />
    protected override BinaryExpression Compare(Expression left, Expression right) => GreaterThan(left, right);

    /// <inheritdoc />
    public override bool IsWorseThan(IEarlyExit other) => (other is ValueOutOfRangeEarlyExit<T> range && Value >= range.Max) || (other is ValueGreaterThanEarlyExit<T> otherExit && Value > otherExit.Value);
}