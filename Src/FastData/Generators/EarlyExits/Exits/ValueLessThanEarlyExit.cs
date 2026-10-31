using System.Linq.Expressions;
using System.Numerics;
using Genbox.FastData.Generators.Abstracts;
using Genbox.FastData.Generators.EarlyExits.Abstracts;
using Genbox.FastData.Internal;

namespace Genbox.FastData.Generators.EarlyExits.Exits;

// inputKey < Value;
/// <summary>Rejects keys that are less than the configured minimum.</summary>
/// <typeparam name="T">The key type.</typeparam>
/// <param name="Value">The inclusive minimum accepted value.</param>
public sealed record ValueLessThanEarlyExit<T>(T Value) : ValueComparisonEarlyExitBase<T>(Value), INumericLowerBound where T : INumber<T>, IMinMaxValue<T>
{
    /// <inheritdoc />
    public override ulong KeyspaceSize => NumericType<T>.IsInteger
        ? unchecked(ulong.CreateTruncating(Value) - ulong.CreateTruncating(T.MinValue))
        : ulong.CreateSaturating(double.CreateChecked(Value) - double.CreateChecked(T.MinValue));

    IEarlyExit? INumericLowerBound.Merge(IEarlyExit upper) => upper is ValueGreaterThanEarlyExit<T> bound
        ? new ValueOutOfRangeEarlyExit<T>(Value, bound.Value, KeyspaceSize, bound.KeyspaceSize)
        : null;

    /// <inheritdoc />
    protected override BinaryExpression Compare(Expression left, Expression right) => LessThan(left, right);

    /// <inheritdoc />
    public override bool IsWorseThan(IEarlyExit other) => (other is ValueOutOfRangeEarlyExit<T> range && Value <= range.Min) || (other is ValueLessThanEarlyExit<T> otherExit && Value < otherExit.Value);
}